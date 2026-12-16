using System.Text.Json;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Bogus;
using NSubstitute;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal sealed class MockAmazonCognitoIdentityProvider
{
    public string RefreshToken = "refresh-token";
    public string ValidMfaCode { get; } = "123456";
    public string ValidAuthenticationSession { get; } = "valid-auth-session";
    public string InvalidPassword { get; } = "invalid-password";
    public string ValidForgotPasswordCode { get; } = "123456";
    public MockUser TestUser { get; } =
        new MockUser()
        {
            Username = "test-user",
            Password = "test-user-password-123",
            Email = "example@email.com",
            EmailVerified = true,
            SubjectId = "b7f3c5f9-8b2d-4a71-9e6c-3d4f0a8c1e52",
        };

    public IReadOnlyCollection<MockUser> Users => _users;

    public IAmazonCognitoIdentityProvider Mock { get; init; } =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    public IReadOnlyList<ResetPasswordCommand> ResetPasswordCommands => _resetPasswordCommands;

    private List<MockUser> _users;
    private List<ResetPasswordCommand> _resetPasswordCommands = new();

    private readonly HashSet<string> _mfaSessions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _phoneNumbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _verifiedPhoneNumbers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _revokedRefreshTokens = new(StringComparer.Ordinal);
    private readonly HashSet<string> _globallySignedOutUsers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> _selectableMfaTypes = new(StringComparer.Ordinal);

    public IReadOnlyCollection<string> GloballySignedOutUsers => _globallySignedOutUsers;

    public MockAmazonCognitoIdentityProvider()
    {
        _users = [TestUser];

        Mock.AdminCreateUserAsync(Arg.Any<AdminCreateUserRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                (callInfo) =>
                {
                    var request = callInfo.Arg<AdminCreateUserRequest>();
                    var subjectId = Guid.NewGuid().ToString();
                    var email =
                        request
                            .UserAttributes.FirstOrDefault(x =>
                                string.Equals(x.Name, "email", StringComparison.Ordinal)
                            )
                            ?.Value
                        ?? throw new InvalidOperationException(
                            "Expecting email attribute to be set."
                        );

                    var emailVerified =
                        request
                            .UserAttributes.FirstOrDefault(x =>
                                string.Equals(x.Name, "email_verified", StringComparison.Ordinal)
                            )
                            ?.Value.Equals($"{true}", StringComparison.OrdinalIgnoreCase)
                        ?? false;

                    var newUser = new MockUser()
                    {
                        Username = request.Username,
                        SubjectId = subjectId,
                        Email = email,
                        EmailVerified = emailVerified,
                    };
                    _users.Add(newUser);

                    return new AdminCreateUserResponse()
                    {
                        User = new UserType()
                        {
                            Attributes = [new() { Name = "sub", Value = subjectId }],
                        },
                    };
                }
            );

        Mock.AdminDeleteUserAsync(Arg.Any<AdminDeleteUserRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminDeleteUserRequest>();
                var user = _users.SingleOrDefault(x =>
                    string.Equals(x.Username, request.Username, StringComparison.Ordinal)
                );

                if (user is null)
                {
                    throw new UserNotFoundException($"User '{request.Username}' not found.");
                }

                _users.Remove(user);
                return Task.FromResult(new AdminDeleteUserResponse());
            });

        Mock.AdminSetUserPasswordAsync(
                Arg.Any<AdminSetUserPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminSetUserPasswordRequest>();
                var password = request.Password;

                if (string.Equals(password, InvalidPassword, StringComparison.Ordinal))
                {
                    throw new InvalidPasswordException();
                }

                return Task.FromResult(new AdminSetUserPasswordResponse());
            });

        Mock.GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<GetTokensFromRefreshTokenRequest>();

                if (IsValidRefreshToken(request.RefreshToken))
                {
                    return Task.FromResult(
                        new GetTokensFromRefreshTokenResponse
                        {
                            AuthenticationResult = new AuthenticationResultType
                            {
                                AccessToken = "access-token",
                                IdToken = "id-token",
                                RefreshToken = RefreshToken,
                            },
                        }
                    );
                }
                else
                {
                    throw new NotAuthorizedException("Invalid refresh token.");
                }
            });

        Mock.RevokeTokenAsync(Arg.Any<RevokeTokenRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<RevokeTokenRequest>();

                if (!IsValidRefreshToken(request.Token))
                {
                    throw new NotAuthorizedException("Invalid refresh token.");
                }

                _revokedRefreshTokens.Add(request.Token);
                return Task.FromResult(new RevokeTokenResponse());
            });

        Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminInitiateAuthRequest>();

                var username = request.AuthParameters["USERNAME"];

                var user = _users.SingleOrDefault(x =>
                    string.Equals(x.Username, username, StringComparison.Ordinal)
                );

                if (user is null)
                {
                    throw new UserNotFoundException($"User '{username}' not found.");
                }

                if (
                    request.AuthParameters.TryGetValue("PASSWORD", out string? password)
                    && string.Equals(password, InvalidPassword, StringComparison.Ordinal)
                )
                {
                    throw new NotAuthorizedException("Incorrect username or password.");
                }

                if (_selectableMfaTypes.TryGetValue(username, out string[]? mfasCanChoose))
                {
                    var session = Guid.NewGuid().ToString();
                    _mfaSessions.Add(session);

                    return Task.FromResult(
                        new AdminInitiateAuthResponse
                        {
                            ChallengeName = ChallengeNameType.SELECT_MFA_TYPE,
                            Session = session,
                            ChallengeParameters = new Dictionary<string, string>(
                                StringComparer.Ordinal
                            )
                            {
                                ["MFAS_CAN_CHOOSE"] = JsonSerializer.Serialize(mfasCanChoose),
                            },
                        }
                    );
                }

                if (_phoneNumbers.ContainsKey(username))
                {
                    var session = Guid.NewGuid().ToString();
                    _mfaSessions.Add(session);

                    return Task.FromResult(
                        new AdminInitiateAuthResponse
                        {
                            ChallengeName = ChallengeNameType.SMS_MFA,
                            Session = session,
                        }
                    );
                }

                if (!user.MfaSetup)
                {
                    var session = Guid.NewGuid().ToString();
                    _mfaSessions.Add(session);

                    return Task.FromResult(
                        new AdminInitiateAuthResponse
                        {
                            ChallengeName = ChallengeNameType.MFA_SETUP,
                            Session = session,
                        }
                    );
                }

                return Task.FromResult(
                    new AdminInitiateAuthResponse
                    {
                        AuthenticationResult = new AuthenticationResultType
                        {
                            AccessToken = "access-token",
                            IdToken = "id-token",
                            RefreshToken = RefreshToken,
                        },
                    }
                );
            });

        Mock.AssociateSoftwareTokenAsync(
                Arg.Any<AssociateSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AssociateSoftwareTokenRequest>();

                if (request.AccessToken is null && !IsSessionIdValid(request.Session))
                {
                    throw new NotAuthorizedException("Invalid authentication session.");
                }

                var newSession = Guid.NewGuid().ToString();
                _mfaSessions.Add(newSession);

                return Task.FromResult(
                    new AssociateSoftwareTokenResponse
                    {
                        SecretCode = "JBSWY3DPEHPK3PXP",
                        Session = newSession,
                    }
                );
            });

        Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<VerifySoftwareTokenRequest>();

                if (!IsSessionIdValid(request.Session))
                {
                    throw new NotAuthorizedException("Invalid authentication session.");
                }

                if (!IsValidMfaToken(request.UserCode))
                {
                    throw new EnableSoftwareTokenMFAException("Code mismatch");
                }

                var newSession = Guid.NewGuid().ToString();
                _mfaSessions.Add(newSession);

                return Task.FromResult(
                    new VerifySoftwareTokenResponse
                    {
                        Status = VerifySoftwareTokenResponseType.SUCCESS,
                        Session = newSession,
                    }
                );
            });

        Mock.AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminUpdateUserAttributesRequest>();
                var newEmailValue = request
                    .UserAttributes.FirstOrDefault(x =>
                        string.Equals(x.Name, "email", StringComparison.Ordinal)
                    )
                    ?.Value;
                var emailVerified =
                    request
                        .UserAttributes.FirstOrDefault(x =>
                            string.Equals(x.Name, "email_verified", StringComparison.Ordinal)
                        )
                        ?.Value.Equals($"{true}", StringComparison.OrdinalIgnoreCase)
                    ?? null;
                var newPhoneNumberValue = request
                    .UserAttributes.FirstOrDefault(x =>
                        string.Equals(x.Name, "phone_number", StringComparison.Ordinal)
                    )
                    ?.Value;
                if (!string.IsNullOrWhiteSpace(newPhoneNumberValue))
                {
                    _phoneNumbers[request.Username] = newPhoneNumberValue;
                    _verifiedPhoneNumbers.Remove(request.Username);
                }
                bool phoneVerified = request.UserAttributes.Any(x =>
                    string.Equals(x.Name, "phone_number_verified", StringComparison.Ordinal)
                    && x.Value.Equals("true", StringComparison.OrdinalIgnoreCase)
                );
                if (phoneVerified)
                {
                    _verifiedPhoneNumbers.Add(request.Username);
                }
                _users = _users
                    .Select(u =>
                        string.Equals(u.Username, request.Username, StringComparison.Ordinal)
                            ? u with
                            {
                                Email = newEmailValue ?? u.Email,
                                EmailVerified = emailVerified ?? u.EmailVerified,
                            }
                            : u
                    )
                    .ToList();
                return Task.FromResult(new AdminUpdateUserAttributesResponse());
            });

        Mock.UpdateUserAttributesAsync(
                Arg.Any<UpdateUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(new UpdateUserAttributesResponse()));

        Mock.GetUserAttributeVerificationCodeAsync(
                Arg.Any<GetUserAttributeVerificationCodeRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(new GetUserAttributeVerificationCodeResponse()));

        Mock.VerifyUserAttributeAsync(
                Arg.Any<VerifyUserAttributeRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<VerifyUserAttributeRequest>();
                if (!IsValidMfaToken(request.Code))
                {
                    throw new CodeMismatchException("Invalid code.");
                }
                return Task.FromResult(new VerifyUserAttributeResponse());
            });

        Mock.ChangePasswordAsync(Arg.Any<ChangePasswordRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<ChangePasswordRequest>();
                if (
                    !string.Equals(
                        request.PreviousPassword,
                        TestUser.Password,
                        StringComparison.Ordinal
                    )
                )
                {
                    throw new NotAuthorizedException("Incorrect username or password.");
                }

                if (
                    string.Equals(
                        request.ProposedPassword,
                        InvalidPassword,
                        StringComparison.Ordinal
                    )
                )
                {
                    throw new InvalidPasswordException("Password does not conform to policy.");
                }

                return Task.FromResult(new ChangePasswordResponse());
            });

        Mock.GlobalSignOutAsync(Arg.Any<GlobalSignOutRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GlobalSignOutResponse()));

        Mock.AdminGetUserAsync(Arg.Any<AdminGetUserRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminGetUserRequest>();
                var user = _users.SingleOrDefault(x =>
                    string.Equals(x.Username, request.Username, StringComparison.Ordinal)
                );

                if (user is null)
                {
                    throw new UserNotFoundException($"User '{request.Username}' not found.");
                }

                List<AttributeType> attributes = [new() { Name = "email", Value = user.Email }];
                List<string> mfaSettings = [];
                bool smsEnabled = _phoneNumbers.TryGetValue(user.Username, out string? phoneNumber);

                if (smsEnabled)
                {
                    attributes.Add(new() { Name = "phone_number", Value = phoneNumber });
                    attributes.Add(
                        new()
                        {
                            Name = "phone_number_verified",
                            Value = _verifiedPhoneNumbers.Contains(user.Username)
                                ? "true"
                                : "false",
                        }
                    );
                    mfaSettings.Add("SMS_MFA");
                }

                if (user.MfaSetup)
                {
                    mfaSettings.Add("SOFTWARE_TOKEN_MFA");
                }

                string? preferredMfa = null;
                if (user.MfaSetup)
                {
                    preferredMfa = "SOFTWARE_TOKEN_MFA";
                }
                else if (smsEnabled)
                {
                    preferredMfa = "SMS_MFA";
                }

                return Task.FromResult(
                    new AdminGetUserResponse
                    {
                        Username = user.Username,
                        UserAttributes = attributes,
                        UserMFASettingList = mfaSettings,
                        PreferredMfaSetting = preferredMfa,
                    }
                );
            });

        Mock.AdminGetUserAuthFactorsAsync(
                Arg.Any<AdminGetUserAuthFactorsRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(async callInfo =>
            {
                var request = callInfo.Arg<AdminGetUserAuthFactorsRequest>();
                var user = await Mock.AdminGetUserAsync(
                    new AdminGetUserRequest
                    {
                        UserPoolId = request.UserPoolId,
                        Username = request.Username,
                    },
                    callInfo.Arg<CancellationToken>()
                );

                List<string> configured = ["PASSWORD"];
                if (user.UserMFASettingList.Contains("SOFTWARE_TOKEN_MFA", StringComparer.Ordinal))
                {
                    configured.Add("SOFTWARE_TOKEN");
                }

                return new AdminGetUserAuthFactorsResponse
                {
                    Username = user.Username,
                    UserMFASettingList = user.UserMFASettingList,
                    PreferredMfaSetting = user.PreferredMfaSetting,
                    ConfiguredUserAuthFactors = configured,
                };
            });

        Mock.AdminSetUserMFAPreferenceAsync(
                Arg.Any<AdminSetUserMFAPreferenceRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Task.FromResult(new AdminSetUserMFAPreferenceResponse()));

        Mock.AdminRespondToAuthChallengeAsync(
                Arg.Any<AdminRespondToAuthChallengeRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminRespondToAuthChallengeRequest>();

                if (!IsSessionIdValid(request.Session))
                {
                    throw new NotAuthorizedException("Invalid session.");
                }

                var username = request.ChallengeResponses["USERNAME"];
                var user = _users.SingleOrDefault(x =>
                    string.Equals(x.Username, username, StringComparison.Ordinal)
                );

                if (user is null)
                {
                    throw new UserNotFoundException($"User '{username}' not found.");
                }

                if (request.ChallengeName == ChallengeNameType.SELECT_MFA_TYPE)
                {
                    var session = Guid.NewGuid().ToString();
                    _mfaSessions.Add(session);

                    return Task.FromResult(
                        new AdminRespondToAuthChallengeResponse
                        {
                            ChallengeName = ChallengeNameType.FindValue(
                                request.ChallengeResponses["ANSWER"]
                            ),
                            Session = session,
                        }
                    );
                }

                string mfaCode = request.ChallengeResponses.TryGetValue(
                    "SMS_MFA_CODE",
                    out string? smsCode
                )
                    ? smsCode
                    : request.ChallengeResponses["SOFTWARE_TOKEN_MFA_CODE"];
                if (!IsValidMfaToken(mfaCode))
                {
                    throw new CodeMismatchException("Invalid MFA code.");
                }

                // Cognito marks the phone number as verified once an SMS MFA code is accepted.
                if (smsCode is not null)
                {
                    _verifiedPhoneNumbers.Add(username);
                }

                _users = _users.Select(x => x == user ? x with { MfaSetup = true } : x).ToList();

                return Task.FromResult(
                    new AdminRespondToAuthChallengeResponse
                    {
                        AuthenticationResult = new AuthenticationResultType
                        {
                            AccessToken = "access-token",
                            IdToken = "id-token",
                            RefreshToken = RefreshToken,
                        },
                    }
                );
            });

        Mock.AdminSetUserMFAPreferenceAsync(
                Arg.Any<AdminSetUserMFAPreferenceRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminSetUserMFAPreferenceRequest>();
                _ = GetExistingUser(request.Username);

                if (
                    request.SMSMfaSettings?.Enabled == true
                    && !_verifiedPhoneNumbers.Contains(request.Username)
                )
                {
                    throw new InvalidParameterException(
                        "User does not have delivery config set to turn on SMS_MFA"
                    );
                }

                // Like Cognito, changing the preference does not remove a TOTP registration.
                return Task.FromResult(new AdminSetUserMFAPreferenceResponse());
            });

        Mock.AdminDeleteSoftwareTokenAsync(
                Arg.Any<AdminDeleteSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminDeleteSoftwareTokenRequest>();
                var user = GetExistingUser(request.Username);

                if (!user.MfaSetup)
                {
                    throw new ResourceNotFoundException(
                        $"User '{request.Username}' has no software token."
                    );
                }

                _users = _users.Select(x => x == user ? x with { MfaSetup = false } : x).ToList();
                return Task.FromResult(new AdminDeleteSoftwareTokenResponse());
            });

        Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminDeleteUserAttributesRequest>();
                _ = GetExistingUser(request.Username);

                if (request.UserAttributeNames.Contains("phone_number", StringComparer.Ordinal))
                {
                    _phoneNumbers.Remove(request.Username);
                    _verifiedPhoneNumbers.Remove(request.Username);
                }

                return Task.FromResult(new AdminDeleteUserAttributesResponse());
            });

        Mock.AdminUserGlobalSignOutAsync(
                Arg.Any<AdminUserGlobalSignOutRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<AdminUserGlobalSignOutRequest>();
                _ = GetExistingUser(request.Username);

                _globallySignedOutUsers.Add(request.Username);
                return Task.FromResult(new AdminUserGlobalSignOutResponse());
            });

        Mock.ForgotPasswordAsync(Arg.Any<ForgotPasswordRequest>(), Arg.Any<CancellationToken>())
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<ForgotPasswordRequest>();

                _resetPasswordCommands.Add(new() { Username = request.Username });

                return Task.FromResult(new ForgotPasswordResponse());
            });

        Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(callInfo =>
            {
                var request = callInfo.Arg<ConfirmForgotPasswordRequest>();

                _resetPasswordCommands = _resetPasswordCommands
                    .Select(x =>
                        string.Equals(x.Username, request.Username, StringComparison.Ordinal)
                            ? x with
                            {
                                UpdatedPassword = request.Password,
                            }
                            : x
                    )
                    .ToList();

                if (
                    !string.Equals(
                        request.ConfirmationCode,
                        ValidForgotPasswordCode,
                        StringComparison.Ordinal
                    )
                )
                {
                    throw new CodeMismatchException("Invalid confirmation code.");
                }

                if (string.Equals(request.Password, InvalidPassword, StringComparison.Ordinal))
                {
                    throw new InvalidPasswordException();
                }

                return Task.FromResult(new ConfirmForgotPasswordResponse());
            });
    }

    private bool IsValidRefreshToken(string refreshToken)
    {
        return string.Equals(refreshToken, RefreshToken, StringComparison.Ordinal)
            && !_revokedRefreshTokens.Contains(refreshToken);
    }

    private bool IsValidMfaToken(string userCode)
    {
        return string.Equals(userCode, ValidMfaCode, StringComparison.Ordinal);
    }

    private bool IsSessionIdValid(string session)
    {
        return string.Equals(ValidAuthenticationSession, session, StringComparison.Ordinal)
            || _mfaSessions.Contains(session);
    }

    private MockUser GetExistingUser(string username)
    {
        return _users.SingleOrDefault(x =>
                string.Equals(x.Username, username, StringComparison.Ordinal)
            ) ?? throw new UserNotFoundException($"User '{username}' not found.");
    }

    internal bool HasPhoneNumber(CognitoUsername username)
    {
        return _phoneNumbers.ContainsKey(username.Value);
    }

    internal void SetPhoneNumber(CognitoUsername username, string phoneNumber)
    {
        _phoneNumbers[username.Value] = phoneNumber;
    }

    internal void MarkPhoneNumberAsVerified(CognitoUsername username)
    {
        _verifiedPhoneNumbers.Add(username.Value);
    }

    internal void RequireMfaTypeSelection(CognitoUsername username, params string[] mfasCanChoose)
    {
        _selectableMfaTypes[username.Value] = mfasCanChoose;
    }

    internal void AddCurrentUser(MockUser mockUser)
    {
        _users.Add(mockUser);
    }

    /// <summary>
    /// Turns authenticator-app MFA on or off for <paramref name="username"/>, as
    /// <c>AdminGetUser</c> reports it.
    /// </summary>
    internal void SetSoftwareTokenMfa(string username, bool enabled)
    {
        _users = _users
            .Select(x =>
                string.Equals(x.Username, username, StringComparison.Ordinal)
                    ? x with
                    {
                        MfaSetup = enabled,
                    }
                    : x
            )
            .ToList();
    }

    internal MockUser? GetUser(CognitoUsername targetUser)
    {
        return _users.FirstOrDefault(x =>
            string.Equals(x.Username, targetUser.Value, StringComparison.Ordinal)
        );
    }

    internal MockUser? GetUserByEmail(string value)
    {
        return _users.FirstOrDefault(x => string.Equals(x.Email, value, StringComparison.Ordinal));
    }

    public sealed class MockUserFaker : Faker<MockUser>
    {
        public MockUserFaker()
        {
            RuleFor(x => x.Username, f => f.Internet.UserName());
            RuleFor(x => x.SubjectId, f => f.Random.Guid().ToString());
        }
    }

    public sealed record ResetPasswordCommand
    {
        public required string Username { get; init; }
        public string? UpdatedPassword { get; init; }
    };
}
