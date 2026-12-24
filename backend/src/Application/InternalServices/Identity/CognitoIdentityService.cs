using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Options;
using PhoneNumbers;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Persistence.Entities.Identity;
using CreateNewUserResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.CreateNewUserError>;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using LogLevel = Microsoft.Extensions.Logging.LogLevel;
using RefreshAuthenticationTokenResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;
using UpdatePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.UpdatePasswordError>;

namespace UKPS.Api.Application.InternalServices.Identity;

internal sealed partial class CognitoIdentityService : IIdentityService
{
    /// <summary>
    /// How long a refresh waits for Cognito. It must stay below the frontend proxy's timeout for
    /// the refresh route.
    /// </summary>
    /// <remarks>
    /// Cognito rotates the refresh token, so abandoning a call it has completed loses the new
    /// token, and the old one stops working after a short grace period. The refresh call is
    /// therefore not cancelled when the request is aborted, only by this bound, which the frontend
    /// proxy waits longer than, so a completed rotation always reaches the browser.
    /// </remarks>
    internal static readonly TimeSpan _refreshTimeout = TimeSpan.FromSeconds(10);

    internal const string NoRetryClientKey = "cognito-no-retry";

    private readonly IAmazonCognitoIdentityProvider _cognito;
    private readonly IAmazonCognitoIdentityProvider _cognitoWithoutRetries;
    private readonly IOptions<CognitoOptions> _options;
    private readonly ILogger<CognitoIdentityService> _logger;

    public CognitoIdentityService(
        IAmazonCognitoIdentityProvider cognito,
        [FromKeyedServices(NoRetryClientKey)] IAmazonCognitoIdentityProvider cognitoWithoutRetries,
        IOptions<CognitoOptions> options,
        ILogger<CognitoIdentityService> logger
    )
    {
        _cognito = cognito;
        _cognitoWithoutRetries = cognitoWithoutRetries;
        _options = options;
        _logger = logger;
    }

    public async Task<CreateNewUserResult> CreateNewUser(
        CognitoUsername cognitoUsername,
        string email,
        CancellationToken cancellationToken
    )
    {
        var request = new AdminCreateUserRequest
        {
            UserPoolId = _options.Value.UserPoolId,
            Username = cognitoUsername.Value,
            UserAttributes = [new() { Name = "email", Value = email }],
            MessageAction = "SUPPRESS",
        };

        try
        {
            await _cognito.AdminCreateUserAsync(request, cancellationToken);
            return CreateNewUserResult.Ok();
        }
        catch (UsernameExistsException)
        {
            return CreateNewUserResult.Err(new CreateNewUserError.UsernameAlreadyExists());
        }
    }

    public async Task<UpdatePasswordResult> UpdatePassword(
        CognitoUsername cognitoUsername,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        var request = new AdminSetUserPasswordRequest
        {
            UserPoolId = _options.Value.UserPoolId,
            Username = cognitoUsername.Value,
            Password = newPassword,
            Permanent = true,
        };

        try
        {
            await _cognitoWithoutRetries.AdminSetUserPasswordAsync(request, cancellationToken);
        }
        catch (InvalidPasswordException)
        {
            return UpdatePasswordResult.Err(new UpdatePasswordError.InvalidPassword());
        }

        return UpdatePasswordResult.Ok();
    }

    public Task<InitiatedAuthenticationResult> InitiateAuthentication(
        CognitoUsername cognitoUsername,
        string newPassword,
        MfaMethod? preferredMfaMethod,
        CancellationToken cancellationToken
    )
    {
        return SendCognitoAuthRequest(async () =>
        {
            AdminInitiateAuthResponse cognitoResponse = await _cognito.AdminInitiateAuthAsync(
                new AdminInitiateAuthRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    ClientId = _options.Value.ClientId,
                    AuthFlow = AuthFlowType.ADMIN_USER_PASSWORD_AUTH,
                    AuthParameters = new Dictionary<string, string>(StringComparer.InvariantCulture)
                    {
                        ["USERNAME"] = cognitoUsername.Value,
                        ["PASSWORD"] = newPassword,
                        ["SECRET_HASH"] = GenerateSecretHash(
                            cognitoUsername,
                            _options.Value.ClientId,
                            _options.Value.ClientSecret
                        ),
                    },
                },
                cancellationToken
            );

            if (cognitoResponse is null)
            {
                return null;
            }

            if (cognitoResponse.ChallengeName == ChallengeNameType.SELECT_MFA_TYPE)
            {
                return await RespondToSelectMfaTypeChallenge(
                    cognitoUsername,
                    cognitoResponse,
                    preferredMfaMethod,
                    cancellationToken
                );
            }

            return new()
            {
                ChallengeName = cognitoResponse.ChallengeName,
                Session = cognitoResponse.Session,
                AuthenticationResult = cognitoResponse.AuthenticationResult,
            };
        });
    }

    // Cognito issues SELECT_MFA_TYPE when the user has several MFA methods enabled and none preferred.
    private async Task<AuthResponse?> RespondToSelectMfaTypeChallenge(
        CognitoUsername cognitoUsername,
        AdminInitiateAuthResponse selectMfaTypeResponse,
        MfaMethod? preferredMfaMethod,
        CancellationToken cancellationToken
    )
    {
        MfaMethod[] availableMethods = ParseMfasCanChoose(
            selectMfaTypeResponse.ChallengeParameters
        );
        MfaMethod chosenMethod = ChooseMfaMethod(availableMethods, preferredMfaMethod);

        AdminRespondToAuthChallengeResponse challengeResponse =
            await _cognito.AdminRespondToAuthChallengeAsync(
                new AdminRespondToAuthChallengeRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    ClientId = _options.Value.ClientId,
                    ChallengeName = ChallengeNameType.SELECT_MFA_TYPE,
                    Session = selectMfaTypeResponse.Session,
                    ChallengeResponses = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["USERNAME"] = cognitoUsername.Value,
                        ["ANSWER"] = ToCognitoChallengeName(chosenMethod).Value,
                        ["SECRET_HASH"] = GenerateSecretHash(
                            cognitoUsername,
                            _options.Value.ClientId,
                            _options.Value.ClientSecret
                        ),
                    },
                },
                cancellationToken
            );

        return challengeResponse is null
            ? null
            : new()
            {
                ChallengeName = challengeResponse.ChallengeName,
                Session = challengeResponse.Session,
                AuthenticationResult = challengeResponse.AuthenticationResult,
                AlternativeMfaMethods = [.. availableMethods.Where(m => m != chosenMethod)],
            };
    }

    private async Task<MfaMethod> InferMfaMethodFromUserSettings(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        UserMfaDetails? details = await GetUserMfaDetails(cognitoUsername, cancellationToken);
        return details?.EnabledMethods is [MfaMethod.Sms]
            ? MfaMethod.Sms
            : MfaMethod.AuthenticatorApp;
    }

    private static MfaMethod[] ParseMfasCanChoose(Dictionary<string, string>? challengeParameters)
    {
        string? raw = challengeParameters?.GetValueOrDefault("MFAS_CAN_CHOOSE");
        string[] names = string.IsNullOrEmpty(raw)
            ? []
            : JsonSerializer.Deserialize<string[]>(raw) ?? [];

        MfaMethod[] methods =
        [
            .. names.Select(FromCognitoChallengeName).OfType<MfaMethod>().Distinct(),
        ];

        return methods.Length > 0
            ? methods
            : throw new NotSupportedException(
                $"SELECT_MFA_TYPE offered no supported MFA methods [{raw}]."
            );
    }

    private static MfaMethod ChooseMfaMethod(MfaMethod[] availableMethods, MfaMethod? preferred)
    {
        if (preferred is { } p && availableMethods.Contains(p))
        {
            return p;
        }
        if (availableMethods.Contains(MfaMethod.AuthenticatorApp))
        {
            return MfaMethod.AuthenticatorApp;
        }
        return availableMethods[0];
    }

    private static ChallengeNameType ToCognitoChallengeName(MfaMethod method) =>
        method switch
        {
            MfaMethod.AuthenticatorApp => ChallengeNameType.SOFTWARE_TOKEN_MFA,
            MfaMethod.Sms => ChallengeNameType.SMS_MFA,
            _ => throw new UnreachableException(),
        };

    private static MfaMethod? FromCognitoChallengeName(string name) =>
        name switch
        {
            "SOFTWARE_TOKEN_MFA" => MfaMethod.AuthenticatorApp,
            "SMS_MFA" => MfaMethod.Sms,
            _ => null,
        };

    public async Task UpdateUserEmail(
        CognitoUsername cognitoUsername,
        string updatedEmail,
        CancellationToken cancellationToken
    )
    {
        await _cognito.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
                UserAttributes =
                [
                    new AttributeType { Name = "email", Value = updatedEmail },
                    new AttributeType { Name = "email_verified", Value = "true" },
                ],
            },
            cancellationToken
        );
    }

    public async Task DeleteUser(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _cognito.AdminDeleteUserAsync(
                new AdminDeleteUserRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    Username = cognitoUsername.Value,
                },
                cancellationToken
            );
        }
        catch (UserNotFoundException)
        {
            // Already gone (e.g. a retry after a partial failure), so treat as deleted.
            LogCognitoUserAlreadyDeleted(cognitoUsername.Value);
        }
    }

    public async Task<RefreshAuthenticationTokenResult> RefreshAuthenticationToken(
        string refreshToken,
        CancellationToken cancellationToken
    )
    {
        LogRefreshingCognitoToken(_options.Value.ClientId, refreshToken?.Length ?? 0);
        // Not tied to the request being aborted; see _refreshTimeout.
        using var timeout = new CancellationTokenSource(_refreshTimeout);
        try
        {
            var cognitoResponse = await _cognito.GetTokensFromRefreshTokenAsync(
                new GetTokensFromRefreshTokenRequest
                {
                    ClientId = _options.Value.ClientId,
                    ClientSecret = _options.Value.ClientSecret,
                    RefreshToken = refreshToken,
                },
                timeout.Token
            );

            AuthenticationResultType? auth = cognitoResponse?.AuthenticationResult;
            if (auth is null)
            {
                LogCognitoRefreshUnavailable("Cognito returned no authentication result.", null);
                return RefreshAuthenticationTokenResult.Err(
                    new RefreshAuthenticationTokenError.Unavailable()
                );
            }

            return RefreshAuthenticationTokenResult.Ok(
                new AuthenticationCredentialsDto
                {
                    AccessToken = auth.AccessToken,
                    RefreshToken = auth.RefreshToken,
                }
            );
        }
        catch (RefreshTokenReuseException ex)
        {
            LogCognitoRefreshTokenRejected(ex.Message, ex);
            return RefreshAuthenticationTokenResult.Err(
                new RefreshAuthenticationTokenError.CredentialsRejected()
            );
        }
        catch (NotAuthorizedException ex) when (IsRefreshTokenRejection(ex))
        {
            LogCognitoRefreshTokenRejected(ex.Message, ex);
            return RefreshAuthenticationTokenResult.Err(
                new RefreshAuthenticationTokenError.CredentialsRejected()
            );
        }
        // Anything else, including a NotAuthorizedException about the app client (such as a wrong
        // client secret), throttling or an outage, says nothing about the user's session. Treating
        // it as a rejection would sign every active user out.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogCognitoRefreshUnavailable(ex.Message, ex);
            return RefreshAuthenticationTokenResult.Err(
                new RefreshAuthenticationTokenError.Unavailable()
            );
        }
    }

    // Cognito reports an invalid, expired or revoked refresh token as a NotAuthorizedException
    // whose message names the refresh token ("Invalid Refresh Token", "Refresh Token has expired",
    // "Refresh Token has been revoked"). It uses the same exception for client errors, so only
    // these are treated as the session ending. If Cognito changes the wording, expired sessions are
    // reported as unavailable, which keeps the user's work and offers sign-in rather than losing it.
    private static bool IsRefreshTokenRejection(NotAuthorizedException exception) =>
        exception.Message.Contains("refresh token", StringComparison.OrdinalIgnoreCase);

    public async Task RevokeRefreshToken(string refreshToken, CancellationToken cancellationToken)
    {
        try
        {
            await _cognito.RevokeTokenAsync(
                new RevokeTokenRequest
                {
                    ClientId = _options.Value.ClientId,
                    ClientSecret = _options.Value.ClientSecret,
                    Token = refreshToken,
                },
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is NotAuthorizedException or InvalidParameterException)
        {
            LogCognitoTokenRevocationIgnored(ex.Message, ex);
        }
        // Sign-out must still clear the local session when Cognito is unavailable or throttling.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogCognitoTokenRevocationFailed(ex.Message, ex);
        }
    }

    public async Task<AssociateSoftwareTokenResult> AssociateSoftwareToken(
        SessionIdentifier sessionIdentifier,
        CancellationToken cancellationToken
    )
    {
        // Without retries, a rejection proves no earlier attempt created a secret, so callers can
        // give back a step-up token.
        var (client, request) = sessionIdentifier.Match(
            onSession: x => (_cognito, new AssociateSoftwareTokenRequest { Session = x.Value }),
            onToken: x =>
                (
                    _cognitoWithoutRetries,
                    new AssociateSoftwareTokenRequest { AccessToken = x.Value }
                )
        );
        var associateResponse = await client.AssociateSoftwareTokenAsync(
            request,
            cancellationToken
        );

        return new()
        {
            Secret = associateResponse.SecretCode,
            AuthenticationSession = associateResponse.Session,
        };
    }

    public async Task VerifySoftwareTokenWithAccessToken(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    )
    {
        VerifySoftwareTokenResponse verifyResponse = await _cognito.VerifySoftwareTokenAsync(
            new VerifySoftwareTokenRequest { AccessToken = accessToken, UserCode = code },
            cancellationToken
        );

        if (verifyResponse.Status != VerifySoftwareTokenResponseType.SUCCESS)
            throw new CodeMismatchException("Invalid verification code.");
    }

    public async Task<AuthenticationCredentialsDto> VerifySoftwareTokenWithSession(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        CancellationToken cancellationToken
    )
    {
        VerifySoftwareTokenResponse verifyResponse = await _cognito.VerifySoftwareTokenAsync(
            new VerifySoftwareTokenRequest { Session = authenticationSession, UserCode = code },
            cancellationToken
        );
        AdminRespondToAuthChallengeResponse challengeResponse =
            await _cognito.AdminRespondToAuthChallengeAsync(
                new AdminRespondToAuthChallengeRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    ClientId = _options.Value.ClientId,
                    ChallengeName = ChallengeNameType.MFA_SETUP,
                    Session = verifyResponse.Session,
                    ChallengeResponses = new Dictionary<string, string>(StringComparer.Ordinal)
                    {
                        ["USERNAME"] = cognitoUsername.Value,
                        ["SECRET_HASH"] = GenerateSecretHash(
                            cognitoUsername,
                            _options.Value.ClientId,
                            _options.Value.ClientSecret
                        ),
                        ["SOFTWARE_TOKEN_MFA_CODE"] = code,
                    },
                },
                cancellationToken
            );

        AuthenticationResultType auth =
            challengeResponse.AuthenticationResult
            ?? throw new NotAuthorizedException(
                "Cognito MFA setup did not return authentication credentials."
            );

        return new AuthenticationCredentialsDto
        {
            AccessToken = auth.AccessToken,
            RefreshToken = auth.RefreshToken,
        };
    }

    public async Task MarkEmailAsVerified(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        await _cognito.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
                UserAttributes = [new AttributeType { Name = "email_verified", Value = "true" }],
            },
            cancellationToken
        );
    }

    public async Task<InitiatedAuthenticationResult> RespondToMultiFactorAuthenticationChallenge(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        MfaMethod? mfaMethod,
        CancellationToken cancellationToken
    )
    {
        MfaMethod method =
            mfaMethod ?? await InferMfaMethodFromUserSettings(cognitoUsername, cancellationToken);
        ChallengeNameType challengeName = ToCognitoChallengeName(method);
        string codeKey = method == MfaMethod.Sms ? "SMS_MFA_CODE" : "SOFTWARE_TOKEN_MFA_CODE";

        try
        {
            return await SendCognitoAuthRequest(async () =>
            {
                var cognitoResponse = await _cognito.AdminRespondToAuthChallengeAsync(
                    new AdminRespondToAuthChallengeRequest
                    {
                        UserPoolId = _options.Value.UserPoolId,
                        ClientId = _options.Value.ClientId,
                        ChallengeName = challengeName,
                        Session = authenticationSession,
                        ChallengeResponses = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["USERNAME"] = cognitoUsername.Value,
                            [codeKey] = code,
                            ["SECRET_HASH"] = GenerateSecretHash(
                                cognitoUsername,
                                _options.Value.ClientId,
                                _options.Value.ClientSecret
                            ),
                        },
                    },
                    cancellationToken
                );
                return cognitoResponse is null
                    ? null
                    : new()
                    {
                        ChallengeName = cognitoResponse.ChallengeName,
                        Session = cognitoResponse.Session,
                        AuthenticationResult = cognitoResponse.AuthenticationResult,
                    };
            });
        }
        catch (EnableSoftwareTokenMFAException)
        {
            return InitiatedAuthenticationResult.Err(
                new InitiateAuthenticationError.Unauthorised()
            );
        }
        catch (CodeMismatchException)
        {
            return InitiatedAuthenticationResult.Err(
                new InitiateAuthenticationError.Unauthorised()
            );
        }
        catch (NotAuthorizedException)
        {
            return InitiatedAuthenticationResult.Err(
                new InitiateAuthenticationError.Unauthorised()
            );
        }
    }

    public async Task<AuthenticationCredentialsDto> RespondToSmsMultiFactorAuthenticationChallenge(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        CancellationToken cancellationToken
    )
    {
        try
        {
            AdminRespondToAuthChallengeResponse challengeResponse =
                await _cognito.AdminRespondToAuthChallengeAsync(
                    new AdminRespondToAuthChallengeRequest
                    {
                        UserPoolId = _options.Value.UserPoolId,
                        ClientId = _options.Value.ClientId,
                        ChallengeName = ChallengeNameType.SMS_MFA,
                        Session = authenticationSession,
                        ChallengeResponses = new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["USERNAME"] = cognitoUsername.Value,
                            ["SMS_MFA_CODE"] = code,
                            ["SECRET_HASH"] = GenerateSecretHash(
                                cognitoUsername,
                                _options.Value.ClientId,
                                _options.Value.ClientSecret
                            ),
                        },
                    },
                    cancellationToken
                );

            AuthenticationResultType auth =
                challengeResponse.AuthenticationResult
                ?? throw new NotAuthorizedException(
                    "Cognito SMS MFA challenge did not return authentication credentials."
                );

            return new AuthenticationCredentialsDto
            {
                AccessToken = auth.AccessToken,
                RefreshToken = auth.RefreshToken,
            };
        }
        catch (CodeMismatchException)
        {
            throw new CodeMismatchException("Cognito SMS MFA code did not match.");
        }
        catch (NotAuthorizedException)
        {
            throw;
        }
    }

    public async Task<bool> SendForgottenPasswordCommand(
        CognitoUsername username,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _cognito.ForgotPasswordAsync(
                new ForgotPasswordRequest()
                {
                    ClientId = _options.Value.ClientId,
                    Username = username.Value,
                    SecretHash = GenerateSecretHash(
                        username,
                        _options.Value.ClientId,
                        _options.Value.ClientSecret
                    ),
                },
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is NotAuthorizedException or InvalidParameterException)
        {
            // A disabled user, or one with no verified email: carry on as if a code was sent, so
            // the response does not reveal who has an account. Logged, as these exceptions can
            // also mean a configuration problem.
            LogForgotPasswordCodeNotSent(username.Value, ex.Message, ex);
        }
        catch (LimitExceededException)
        {
            return false;
        }
        catch (TooManyRequestsException)
        {
            return false;
        }
        return true;
    }

    public async Task<ConfirmNewPasswordResult> ConfirmNewPassword(
        CognitoUsername username,
        string confirmationCode,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _cognito.ConfirmForgotPasswordAsync(
                new ConfirmForgotPasswordRequest()
                {
                    ClientId = _options.Value.ClientId,
                    Username = username.Value,
                    ConfirmationCode = confirmationCode,
                    Password = newPassword,
                    SecretHash = GenerateSecretHash(
                        username,
                        _options.Value.ClientId,
                        _options.Value.ClientSecret
                    ),
                },
                cancellationToken
            );
        }
        catch (CodeMismatchException)
        {
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.CodeMismatch());
        }
        catch (NotAuthorizedException)
        {
            // A disabled user: answer as for a wrong code, so the response does not reveal who
            // has an account.
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.CodeMismatch());
        }
        catch (InvalidPasswordException)
        {
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.InvalidPassword());
        }
        catch (LimitExceededException)
        {
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.TooManyRequests());
        }
        catch (TooManyRequestsException)
        {
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.TooManyRequests());
        }
        catch (TooManyFailedAttemptsException)
        {
            return ConfirmNewPasswordResult.Err(
                new ConfirmNewPasswordError.TooManyFailedAttempts()
            );
        }
        catch (ExpiredCodeException)
        {
            return ConfirmNewPasswordResult.Err(new ConfirmNewPasswordError.CodeExpired());
        }
        catch (PasswordHistoryPolicyViolationException)
        {
            return ConfirmNewPasswordResult.Err(
                new ConfirmNewPasswordError.HistoryPolicyViolation()
            );
        }
        return ConfirmNewPasswordResult.Ok();
    }

    public async Task SetUserPhoneNumber(
        CognitoUsername cognitoUsername,
        string phoneNumber,
        CancellationToken cancellationToken
    )
    {
        await _cognito.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
                // Cognito refuses to enable SMS MFA for an unverified number; the SMS MFA challenge
                // that follows proves possession instead.
                UserAttributes =
                [
                    new AttributeType { Name = "phone_number", Value = phoneNumber },
                    new AttributeType { Name = "phone_number_verified", Value = "true" },
                ],
            },
            cancellationToken
        );
    }

    public async Task<SendSmsVerificationCodeResult> InitiateUserPhoneNumberChange(
        CognitoUsername cognitoUsername,
        string phoneNumber,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Admin API so the app client needn't allow writing phone_number, which would let an
            // access token change it directly and bypass step-up. Without retries, a rejection
            // proves no earlier attempt sent a code, so the caller can give back the step-up token.
            await _cognitoWithoutRetries.AdminUpdateUserAttributesAsync(
                new AdminUpdateUserAttributesRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    Username = cognitoUsername.Value,
                    UserAttributes =
                    [
                        new AttributeType { Name = "phone_number", Value = phoneNumber },
                    ],
                },
                cancellationToken
            );
            return SendSmsVerificationCodeResult.Ok();
        }
        catch (AmazonCognitoIdentityProviderException ex)
            when (ex is TooManyRequestsException or LimitExceededException)
        {
            return SendSmsVerificationCodeResult.Err(
                new SendSmsVerificationCodeError.TooManyRequests()
            );
        }
        // A server error leaves the outcome unknown, so it propagates and the token stays consumed.
        catch (AmazonCognitoIdentityProviderException ex)
            when (ex.StatusCode < HttpStatusCode.InternalServerError)
        {
            return SendSmsVerificationCodeResult.Err(
                new SendSmsVerificationCodeError.CodeDeliveryFailed()
            );
        }
    }

    public async Task<SendSmsVerificationCodeResult> SendUserPhoneNumberVerificationCode(
        string accessToken,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _cognito.GetUserAttributeVerificationCodeAsync(
                new GetUserAttributeVerificationCodeRequest
                {
                    AccessToken = accessToken,
                    AttributeName = "phone_number",
                },
                cancellationToken
            );
            return SendSmsVerificationCodeResult.Ok();
        }
        catch (TooManyRequestsException)
        {
            return SendSmsVerificationCodeResult.Err(
                new SendSmsVerificationCodeError.TooManyRequests()
            );
        }
        catch (AmazonCognitoIdentityProviderException)
        {
            return SendSmsVerificationCodeResult.Err(
                new SendSmsVerificationCodeError.CodeDeliveryFailed()
            );
        }
    }

    public async Task VerifyUserPhoneNumber(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    )
    {
        await _cognito.VerifyUserAttributeAsync(
            new VerifyUserAttributeRequest
            {
                AccessToken = accessToken,
                AttributeName = "phone_number",
                Code = code,
            },
            cancellationToken
        );
    }

    public async Task<ChangePasswordResult> ChangePassword(
        string accessToken,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // If a successful response is lost, a retry fails as an incorrect current password.
            await _cognitoWithoutRetries.ChangePasswordAsync(
                new ChangePasswordRequest
                {
                    AccessToken = accessToken,
                    PreviousPassword = currentPassword,
                    ProposedPassword = newPassword,
                },
                cancellationToken
            );
        }
        catch (NotAuthorizedException ex)
        {
            // Cognito also raises this for a revoked or expired access token, so log the
            // message to tell that apart from an incorrect current password.
            LogCognitoChangePasswordNotAuthorized(ex.Message);
            return ChangePasswordResult.Err(new ChangePasswordError.IncorrectCurrentPassword());
        }
        catch (Exception ex) when (ex is InvalidPasswordException or InvalidParameterException)
        {
            return ChangePasswordResult.Err(new ChangePasswordError.InvalidPassword());
        }
        catch (PasswordHistoryPolicyViolationException)
        {
            return ChangePasswordResult.Err(new ChangePasswordError.HistoryPolicyViolation());
        }
        catch (Exception ex) when (ex is LimitExceededException or TooManyRequestsException)
        {
            return ChangePasswordResult.Err(new ChangePasswordError.TooManyRequests());
        }

        return ChangePasswordResult.Ok();
    }

    public async Task GlobalSignOut(string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            await _cognito.GlobalSignOutAsync(
                new GlobalSignOutRequest { AccessToken = accessToken },
                cancellationToken
            );
        }
        // Callers use this after a change that has already happened, such as a password change,
        // so a failure here must not undo or hide that change. Token validation still rejects
        // older access tokens because the user's TokensValidAfter time has been set.
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogCognitoGlobalSignOutFailed(ex.Message, ex);
        }
    }

    public async Task<UserMfaDetails?> GetUserMfaDetails(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        var factors = await _cognito.AdminGetUserAuthFactorsAsync(
            new AdminGetUserAuthFactorsRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
            },
            cancellationToken
        );

        var enabledMfas = factors.UserMFASettingList ?? [];
        var configured = factors.ConfiguredUserAuthFactors ?? [];

        bool authenticatorAppEnabled =
            enabledMfas.Contains("SOFTWARE_TOKEN_MFA", StringComparer.Ordinal)
            || configured.Contains("SOFTWARE_TOKEN", StringComparer.Ordinal);

        // SMS_OTP in ConfiguredUserAuthFactors also covers passwordless sign-in, so it does not imply SMS MFA
        bool smsEnabled = enabledMfas.Contains("SMS_MFA", StringComparer.Ordinal);

        if (!smsEnabled && !authenticatorAppEnabled)
        {
            smsEnabled = string.Equals(
                factors.PreferredMfaSetting,
                "SMS_MFA",
                StringComparison.Ordinal
            );
            authenticatorAppEnabled = string.Equals(
                factors.PreferredMfaSetting,
                "SOFTWARE_TOKEN_MFA",
                StringComparison.Ordinal
            );
            if (!smsEnabled && !authenticatorAppEnabled)
            {
                LogNoRecognizedMfaMethod(
                    cognitoUsername.Value,
                    factors.PreferredMfaSetting,
                    string.Join(",", enabledMfas)
                );
                return null;
            }
        }

        string phoneNumber = smsEnabled
            ? await GetObfuscatedPhoneNumber(cognitoUsername, cancellationToken)
            : string.Empty;

        return new UserMfaDetails
        {
            EnabledMethods = BuildEnabledMfaMethods(authenticatorAppEnabled, smsEnabled),
            MfaPhoneNumber = phoneNumber,
        };
    }

    private static List<MfaMethod> BuildEnabledMfaMethods(
        bool authenticatorAppEnabled,
        bool smsEnabled
    )
    {
        List<MfaMethod> enabledMethods = [];
        if (authenticatorAppEnabled)
        {
            enabledMethods.Add(MfaMethod.AuthenticatorApp);
        }
        if (smsEnabled)
        {
            enabledMethods.Add(MfaMethod.Sms);
        }
        return enabledMethods;
    }

    public async Task<bool> IsPhoneNumberVerified(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        var response = await _cognito.AdminGetUserAsync(
            new AdminGetUserRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
            },
            cancellationToken
        );
        return response.UserAttributes.Any(attr =>
            attr.Name.Equals("phone_number_verified", StringComparison.Ordinal)
            && attr.Value.Equals("true", StringComparison.OrdinalIgnoreCase)
        );
    }

    private async Task<string> GetObfuscatedPhoneNumber(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        var response = await _cognito.AdminGetUserAsync(
            new AdminGetUserRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
            },
            cancellationToken
        );
        var phoneNumberAttribute = response.UserAttributes.FirstOrDefault(attr =>
            attr.Name.Equals("phone_number", StringComparison.Ordinal)
        );
        return ObfuscatePhoneNumber(phoneNumberAttribute?.Value ?? string.Empty);
    }

    public async Task SetUserMfaPreference(
        CognitoUsername cognitoUsername,
        MfaOptions options,
        CancellationToken cancellationToken
    )
    {
        // Both factors are always written so a PreferredMfa flag stored by older code is cleared;
        // otherwise Cognito skips SELECT_MFA_TYPE and the user cannot choose their other method.
        var user = await _cognito.AdminGetUserAsync(
            new AdminGetUserRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
            },
            cancellationToken
        );
        var enabledMfas = user.UserMFASettingList ?? [];
        bool totp =
            options.AuthenticatorAppEnabled
            ?? enabledMfas.Contains("SOFTWARE_TOKEN_MFA", StringComparer.Ordinal);
        bool sms = options.SmsEnabled ?? enabledMfas.Contains("SMS_MFA", StringComparer.Ordinal);

        await _cognito.AdminSetUserMFAPreferenceAsync(
            new AdminSetUserMFAPreferenceRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
                SoftwareTokenMfaSettings = new SoftwareTokenMfaSettingsType
                {
                    Enabled = totp,
                    PreferredMfa = false,
                },
                SMSMfaSettings = new SMSMfaSettingsType { Enabled = sms, PreferredMfa = false },
            },
            cancellationToken
        );
    }

    public async Task<bool> ResetUserMfa(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        try
        {
            // Disable the factors first, so SMS MFA is not still enabled once the phone is removed.
            await SetUserMfaPreference(cognitoUsername, MfaOptions.AllDisabled, cancellationToken);

            // Disabling the preference leaves the TOTP registration in place, so Cognito would
            // still challenge for a code from the old authenticator.
            try
            {
                await _cognito.AdminDeleteSoftwareTokenAsync(
                    new AdminDeleteSoftwareTokenRequest
                    {
                        UserPoolId = _options.Value.UserPoolId,
                        Username = cognitoUsername.Value,
                    },
                    cancellationToken
                );
            }
            catch (ResourceNotFoundException)
            {
                // Cognito throws this when the user has no authenticator app, e.g. SMS-only users.
            }

            // The pool requires MFA and phone numbers are auto-verified. If a verified number
            // stayed on the user, Cognito would issue SMS_MFA instead of MFA_SETUP.
            await DeletePhoneNumber(cognitoUsername, cancellationToken);

            // The old device may be lost or compromised, so revoke the user's refresh tokens.
            // Access tokens already issued are rejected by the caller setting TokensValidAfter.
            await _cognito.AdminUserGlobalSignOutAsync(
                new AdminUserGlobalSignOutRequest
                {
                    UserPoolId = _options.Value.UserPoolId,
                    Username = cognitoUsername.Value,
                },
                cancellationToken
            );

            return true;
        }
        catch (UserNotFoundException)
        {
            return false;
        }
    }

    public async Task RemoveMfaPhoneNumber(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        var user = await _cognito.AdminGetUserAsync(
            new AdminGetUserRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
            },
            cancellationToken
        );
        bool hasPhoneNumber = user.UserAttributes.Any(x =>
            x.Name.Equals("phone_number", StringComparison.Ordinal)
        );
        if (!hasPhoneNumber)
        {
            return;
        }

        await SetUserMfaPreference(
            cognitoUsername,
            new MfaOptions() { SmsEnabled = false },
            cancellationToken
        );
        await DeletePhoneNumber(cognitoUsername, cancellationToken);
    }

    private async Task DeletePhoneNumber(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        await _cognito.AdminDeleteUserAttributesAsync(
            new AdminDeleteUserAttributesRequest
            {
                UserPoolId = _options.Value.UserPoolId,
                Username = cognitoUsername.Value,
                UserAttributeNames = ["phone_number"],
            },
            cancellationToken
        );
    }

    private static string ObfuscatePhoneNumber(string phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return string.Empty;
        }

        try
        {
            PhoneNumberUtil util = PhoneNumberUtil.GetInstance();
            PhoneNumber parsed = util.Parse(phoneNumber, "ZZ");
            string national = util.GetNationalSignificantNumber(parsed);
            string countryCode = "+" + parsed.CountryCode;

            if (national.Length <= 4)
            {
                return countryCode + national;
            }

            string lastFour = national[^4..];
            string masked = new string('*', national.Length - 4);
            return $"{countryCode}{masked}{lastFour}";
        }
        catch (NumberParseException)
        {
            if (phoneNumber.Length <= 4)
            {
                return string.Empty;
            }

            string lastFour = phoneNumber[^4..];
            string masked = new string('*', phoneNumber.Length - 4);
            return $"{masked}{lastFour}";
        }
    }

    private async Task<InitiatedAuthenticationResult> SendCognitoAuthRequest(
        Func<Task<AuthResponse?>> func
    )
    {
        try
        {
            var cognitoResponse = await func();

            if (cognitoResponse?.ChallengeName is not null)
            {
                var session =
                    cognitoResponse.Session
                    ?? throw new InvalidOperationException(
                        "Cognito response challenge has no session."
                    );
                return InitiatedAuthenticationResult.Err(
                    ConvertChallengeToError(
                        cognitoResponse.ChallengeName,
                        session,
                        cognitoResponse.AlternativeMfaMethods
                    )
                );
            }

            var auth = cognitoResponse?.AuthenticationResult;

            if (auth is null)
            {
                return InitiatedAuthenticationResult.Err(
                    new InitiateAuthenticationError.Unauthorised()
                );
            }

            var response = new AuthenticationCredentialsDto
            {
                AccessToken = auth.AccessToken,
                RefreshToken = auth.RefreshToken,
            };
            return InitiatedAuthenticationResult.Ok(response);
        }
        catch (NotAuthorizedException ex)
        {
            LogCognitoAuthenticationFailed(ex.Message);
            return InitiatedAuthenticationResult.Err(
                new InitiateAuthenticationError.Unauthorised()
            );
        }
    }

    private static InitiateAuthenticationError.Challenge ConvertChallengeToError(
        ChallengeNameType challengeName,
        string session,
        MfaMethod[]? alternativeMfaMethods
    )
    {
        var lookup = new Dictionary<ChallengeNameType, UkpsChallengeType>()
        {
            [ChallengeNameType.MFA_SETUP] =
                UkpsChallengeType.MultiFactorAuthenticationSetupRequired,
            [ChallengeNameType.SOFTWARE_TOKEN_MFA] =
                UkpsChallengeType.MultiFactorAuthenticationRequired,
            [ChallengeNameType.SMS_MFA] = UkpsChallengeType.SmsMultiFactorAuthenticationRequired,
        };
        return lookup.TryGetValue(challengeName, out UkpsChallengeType challengeType)
            ? new InitiateAuthenticationError.Challenge(challengeType, session)
            {
                AlternativeMfaMethods = alternativeMfaMethods,
            }
            : throw new NotSupportedException($"Unhandled challenge type [{challengeName}].");
    }

    private static string GenerateSecretHash(
        CognitoUsername cognitoUsername,
        string clientId,
        string clientSecret
    )
    {
        var key = Encoding.UTF8.GetBytes(clientSecret);
        var message = Encoding.UTF8.GetBytes(cognitoUsername.Value + clientId);

        using var hmac = new HMACSHA256(key);
        var hash = hmac.ComputeHash(message);

        return Convert.ToBase64String(hash);
    }

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Refreshing Cognito token. ClientId={ClientId}, RefreshTokenLength={RefreshTokenLength}"
    )]
    private partial void LogRefreshingCognitoToken(string clientId, int refreshTokenLength);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Cognito rejected the refresh token: {Message}"
    )]
    private partial void LogCognitoRefreshTokenRejected(string message, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Cognito token refresh could not be completed: {Message}"
    )]
    private partial void LogCognitoRefreshUnavailable(string message, Exception? exception);

    // A wrong username or password is an expected user error, so no stack trace is logged. It
    // stays at Warning because failed sign-ins are security events worth filtering for.
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cognito authentication failed: {Message}")]
    private partial void LogCognitoAuthenticationFailed(string message);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Cognito rejected password change as not authorised: {Message}"
    )]
    private partial void LogCognitoChangePasswordNotAuthorized(string message);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Cognito user {CognitoUsername} was not found when deleting; treating as already deleted."
    )]
    private partial void LogCognitoUserAlreadyDeleted(string cognitoUsername);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Cognito did not send a password reset code to {CognitoUsername}: {Message}"
    )]
    private partial void LogForgotPasswordCodeNotSent(
        string cognitoUsername,
        string message,
        Exception exception
    );

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Cognito token revocation ignored: {Message}"
    )]
    private partial void LogCognitoTokenRevocationIgnored(string message, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Cognito token revocation failed: {Message}"
    )]
    private partial void LogCognitoTokenRevocationFailed(string message, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No recognized MFA method for Cognito user {CognitoUsername}. PreferredMfaSetting={PreferredMfaSetting}, UserMFASettingList={UserMFASettingList}"
    )]
    private partial void LogNoRecognizedMfaMethod(
        string cognitoUsername,
        string? preferredMfaSetting,
        string userMfaSettingList
    );

    [LoggerMessage(Level = LogLevel.Error, Message = "Cognito global sign-out failed: {Message}")]
    private partial void LogCognitoGlobalSignOutFailed(string message, Exception exception);

    private record AuthResponse
    {
        public required ChallengeNameType? ChallengeName { get; init; }
        public required string? Session { get; init; }
        public required AuthenticationResultType? AuthenticationResult { get; init; }
        public MfaMethod[]? AlternativeMfaMethods { get; init; }
    }
}
