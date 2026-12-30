using System.Security.Cryptography;
using System.Text;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Authentication.SecurityNotification;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using InitiateAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using RefreshAuthenticationTokenResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;

namespace UKPS.Api.Application.Authentication;

internal partial class LoginService : ILoginService
{
    private static readonly TimeSpan _stepUpTokenDeletionTimeout = TimeSpan.FromSeconds(5);

    private readonly IIdentityService _identityService;
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private readonly IUserService _userService;
    private readonly MfaAuditWriter _mfaAuditWriter;
    private readonly PasswordSignInTracker _passwordSignInTracker;
    private readonly IdentityAuthenticationResultMapper _identityAuthenticationResultMapper;
    private readonly AppDbContext _appDbContext;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly AccountRecoveryOptions _accountRecoveryOptions;
    private readonly ILogger<LoginService> _logger;

    public LoginService(
        IIdentityService identityService,
        ICurrentUserInfoService currentUserInfoService,
        IUserService userService,
        MfaAuditWriter mfaAuditWriter,
        PasswordSignInTracker passwordSignInTracker,
        IdentityAuthenticationResultMapper identityAuthenticationResultMapper,
        AppDbContext appDbContext,
        IEmailService emailService,
        IDateTimeProvider dateTimeProvider,
        IOptions<AccountRecoveryOptions> accountRecoveryOptions,
        ILogger<LoginService> logger
    )
    {
        _identityService = identityService;
        _currentUserInfoService = currentUserInfoService;
        _userService = userService;
        _mfaAuditWriter = mfaAuditWriter;
        _passwordSignInTracker = passwordSignInTracker;
        _identityAuthenticationResultMapper = identityAuthenticationResultMapper;
        _appDbContext = appDbContext;
        _emailService = emailService;
        _dateTimeProvider = dateTimeProvider;
        _accountRecoveryOptions = accountRecoveryOptions.Value;
        _logger = logger;
    }

    public async Task<InitiateAuthenticationResult> Login(
        LoginRequest request,
        CancellationToken cancellationToken
    )
    {
        UserLookupResult? lookupResult = await RetrieveUserToLogin(
            request.Username,
            cancellationToken
        );

        if (lookupResult is null)
        {
            return InitiateAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised());
        }

        DateTime passwordCheckedAt = _dateTimeProvider.GetUtcNow();
        IdentityAuthenticationResult identityResult = await InitiateAuthentication(
            lookupResult.User,
            request,
            cancellationToken
        );
        InitiateAuthenticationResult result = await _identityAuthenticationResultMapper.Map(
            identityResult,
            lookupResult.User.Id,
            cancellationToken
        );

        if (
            result.IsErr
            && result.Error
                is InitiateAuthenticationError.Challenge
                {
                    ChallengeType: UkpsChallengeType.MultiFactorAuthenticationSetupRequired,
                } setupChallenge
        )
        {
            result = await StartMultiFactorAuthenticationSetup(
                lookupResult.User,
                setupChallenge,
                cancellationToken
            );
        }

        if (result.IsErr && result.Error is InitiateAuthenticationError.Challenge challenge)
        {
            await _passwordSignInTracker.TrackPasswordChecked(
                lookupResult.User.Id,
                challenge.AuthenticationSession,
                passwordCheckedAt
            );
        }

        return await HandlePostAuthentication(result, lookupResult, cancellationToken);
    }

    public async Task<InitiateAuthenticationResult> RespondToMultiFactorAuthenticationSetupChallenge(
        RespondToMultiFactorAuthenticationSetupChallengeCommand command,
        CancellationToken cancellationToken
    )
    {
        UserLookupResult? lookupResult = await RetrieveUserToLogin(
            command.Username,
            cancellationToken
        );

        if (lookupResult is null)
        {
            return InitiateAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised());
        }

        User user = lookupResult.User;
        AuthenticationCredentialsDto credentials;
        try
        {
            credentials = await _identityService.VerifySoftwareTokenWithSession(
                user.CognitoUsername,
                command.AuthenticationSession,
                command.Code,
                cancellationToken
            );
        }
        catch (Exception ex)
            when (ex
                    is CodeMismatchException
                        or EnableSoftwareTokenMFAException
                        or NotAuthorizedException
            )
        {
            return InitiateAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised());
        }

        await RemoveUnconfirmedPhoneNumber(user);

        // Verified: authenticator registered in Cognito, so finish regardless of client cancel.
        // Audit only once Cognito confirms the MFA preference.
        if (await ApplyTotpMfaPreferenceAsync(user.CognitoUsername, CancellationToken.None))
        {
            await _mfaAuditWriter.TryAddMfaUpdatedAuditAsync(
                user.CognitoUsername,
                MfaMethod.AuthenticatorApp
            );
        }

        InitiateAuthenticationResult result = await HandlePostAuthentication(
            InitiateAuthenticationResult.Ok(credentials),
            lookupResult,
            cancellationToken
        );

        await TrackMfaCompletedIfSignedIn(result, user.Id, command.AuthenticationSession);

        return result;
    }

    public async Task<InitiateAuthenticationResult> RespondToMultiFactorAuthenticationChallenge(
        RespondToMultiFactorAuthenticationChallengeCommand command,
        CancellationToken cancellationToken
    )
    {
        UserLookupResult? lookupResult = await RetrieveUserToLogin(
            command.Username,
            cancellationToken
        );

        if (lookupResult is null)
        {
            return InitiateAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised());
        }

        IdentityAuthenticationResult identityResult =
            await _identityService.RespondToMultiFactorAuthenticationChallenge(
                lookupResult.User.CognitoUsername,
                command.AuthenticationSession,
                command.Code,
                command.MfaMethod,
                cancellationToken
            );
        var result = await _identityAuthenticationResultMapper.Map(
            identityResult,
            lookupResult.User.Id,
            cancellationToken
        );

        result = await HandlePostAuthentication(result, lookupResult, cancellationToken);

        await TrackMfaCompletedIfSignedIn(
            result,
            lookupResult.User.Id,
            command.AuthenticationSession
        );

        return result;
    }

    public Task<RefreshAuthenticationTokenResult> RefreshAuthenticationToken(
        RefreshAuthenticationTokenCommand command,
        CancellationToken cancellationToken
    )
    {
        // Without a refresh cookie there is no session to renew. Rejecting it here also stops an
        // empty token reaching Cognito, which fails it as an invalid parameter rather than a
        // rejected token.
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return Task.FromResult(
                RefreshAuthenticationTokenResult.Err(
                    new RefreshAuthenticationTokenError.CredentialsRejected()
                )
            );
        }

        return _identityService.RefreshAuthenticationToken(command.RefreshToken, cancellationToken);
    }

    public async Task<InitiateForgottenPasswordProcedureResult> InitiateForgottenPasswordProcedure(
        InitiateForgottenPasswordProcedureCommand command,
        CancellationToken cancellationToken
    )
    {
        var user = await _appDbContext.Users.GetByEmailOrDefault(command.Email, cancellationToken);

        var username = user is not null ? user.CognitoUsername : CreateDummyUsername(command.Email);

        var success = await _identityService.SendForgottenPasswordCommand(
            username,
            cancellationToken
        );
        if (!success)
        {
            return InitiateForgottenPasswordProcedureResult.Err(
                new InitiateForgottenPasswordProcedureError.NumberOfAttemptsExceeded()
            );
        }

        return InitiateForgottenPasswordProcedureResult.Ok(); // Return Ok even if the account does not exist to avoid  account enumeration.
    }

    public async Task<ConfirmNewPasswordResult> ConfirmNewPassword(
        ConfirmNewPasswordCommand command,
        CancellationToken cancellationToken
    )
    {
        var user = await _appDbContext.Users.GetByEmailOrDefault(command.Email, cancellationToken);
        var username = user is not null ? user.CognitoUsername : CreateDummyUsername(command.Email);
        var result = await _identityService.ConfirmNewPassword(
            username,
            command.ConfirmationCode,
            command.NewPassword,
            cancellationToken
        );

        if (user is null || !result.IsOk)
            return result;

        await _passwordSignInTracker.TrackPasswordChanged(user.Id, _dateTimeProvider.GetUtcNow());

        await _emailService.SendEmail(
            new SendEmailCommand()
            {
                RecipientAddress = user.WorkEmail,
                PersonIdentifier = user.CognitoUsername,
                Email = new SecurityNotificationEmail() { ChangedValue = ChangedUserData.Password },
            },
            cancellationToken
        );

        return result;
    }

    public async Task SignOut(string refreshToken)
    {
        await TryDeleteStepUpToken();

        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            // Not cancellable: a client disconnecting must not leave the session usable.
            await _identityService.RevokeRefreshToken(refreshToken, CancellationToken.None);
        }
    }

    private async Task TryDeleteStepUpToken()
    {
        // Null when the access token has already expired: sign-out must still succeed, and the
        // step-up token only works in this session.
        if (_currentUserInfoService.GetCurrentSessionId() is not { } sessionId)
        {
            return;
        }

        try
        {
            CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

            // Only cancelled by timeout: a client disconnecting must not leave the token usable.
            using var timeout = new CancellationTokenSource(_stepUpTokenDeletionTimeout);
            await _appDbContext
                .UserStepUpTokens.Where(x =>
                    x.SessionId == sessionId
                    && _appDbContext.Users.Any(u =>
                        u.Id == x.UserId && u.CognitoUsername == username
                    )
                )
                .ExecuteDeleteAsync(timeout.Token);
        }
        catch (OperationCanceledException ex)
        {
            LogStepUpTokenDeletionTimedOut(ex, _stepUpTokenDeletionTimeout.TotalSeconds);
        }
#pragma warning disable CA1031 // Sign-out must still succeed, and the token expires on its own.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogStepUpTokenDeletionFailed(ex);
        }
    }

    private async Task TrackMfaCompletedIfSignedIn(
        InitiateAuthenticationResult result,
        int userId,
        string authenticationSession
    )
    {
        if (result.IsOk)
        {
            await _passwordSignInTracker.TrackMfaCompleted(userId, authenticationSession);
        }
    }

    private async Task<InitiateAuthenticationResult> HandlePostAuthentication(
        InitiateAuthenticationResult result,
        UserLookupResult userLookupResult,
        CancellationToken cancellationToken
    )
    {
        if (result.IsErr)
        {
            return result;
        }

        // Saved now as the pending email checks below can return early.
        if (userLookupResult.User.CompleteMfaReset())
        {
            await _appDbContext.SaveChangesAsync(CancellationToken.None);
        }

        if (userLookupResult.FoundFromPendingEmail)
        {
            var emailUpdateResult = await _userService.UpdateEmailToCompletePendingEmailChange(
                userLookupResult.User.Id,
                cancellationToken
            );

            if (emailUpdateResult.IsErr)
            {
                var error = emailUpdateResult.Error.Match<InitiateAuthenticationError>(
                    notFound: () =>
                        throw new InvalidOperationException(
                            "Failed to update pending email address. User was not found despite previously being found during this request."
                        ),
                    conflictingEmail: () =>
                        throw new InvalidOperationException(
                            "Failed to update pending email address. Conflicting email occurred despite checks to ensure email/pending email uniqueness"
                        ),
                    notVerified: () => new InitiateAuthenticationError.VerificationRequired(),
                    pendingEmailExpired: () => new InitiateAuthenticationError.PendingEmailExpired()
                );
                return InitiateAuthenticationResult.Err(error);
            }
        }

        // A user who left sign-up before setting up MFA still has memberships awaiting setup.
        DateTime now = _dateTimeProvider.GetUtcNow();
        if (userLookupResult.User.FinaliseOutstandingSetup(now))
        {
            await _identityService.MarkEmailAsVerified(
                userLookupResult.User.CognitoUsername,
                cancellationToken
            );
        }

        // Saved along with the organisation reset below.
        userLookupResult.User.RecordSignIn(now);

        await ResetCurrentOrganisation(userLookupResult.User, cancellationToken);

        return result;
    }

    private async Task<IdentityAuthenticationResult> InitiateAuthentication(
        User user,
        LoginRequest request,
        CancellationToken cancellationToken
    )
    {
        IdentityAuthenticationResult result = await _identityService.InitiateAuthentication(
            user.CognitoUsername,
            request.Password,
            request.Preference,
            cancellationToken
        );

        bool hasUnconfirmedPhoneNumber =
            user.IsMfaUnconfirmed
            && result.IsErr
            && result.Error
                is IdentityAuthenticationError.Challenge
                {
                    ChallengeType: UkpsChallengeType.SmsMultiFactorAuthenticationRequired,
                };
        if (!hasUnconfirmedPhoneNumber)
        {
            return result;
        }

        // SMS setup enables the number before its code is entered, so it may be mistyped. Only
        // cleared once the password is accepted, so nobody else can trigger it.
        await _identityService.ResetUserMfa(user.CognitoUsername, cancellationToken);
        return await _identityService.InitiateAuthentication(
            user.CognitoUsername,
            request.Password,
            request.Preference,
            cancellationToken
        );
    }

    private async Task<InitiateAuthenticationResult> StartMultiFactorAuthenticationSetup(
        User user,
        InitiateAuthenticationError.Challenge challenge,
        CancellationToken cancellationToken
    )
    {
        AssociateSoftwareTokenResult association = await _identityService.AssociateSoftwareToken(
            new SessionIdentifier.AuthenticationSession(challenge.AuthenticationSession),
            cancellationToken
        );

        return InitiateAuthenticationResult.Err(
            new InitiateAuthenticationError.Challenge(
                UkpsChallengeType.MultiFactorAuthenticationSetupRequired,
                association.AuthenticationSession
            )
            {
                OtpAuthUri = new OptAuthUri(user.WorkEmail, association.Secret).ToUri(),
            }
        );
    }

    private async Task<UserLookupResult?> RetrieveUserToLogin(
        string emailUsername,
        CancellationToken cancellationToken
    )
    {
        static IQueryable<User> ApplyRequiredInclusions(IQueryable<User> users)
        {
            return users.Include(x => x.UserOrgMemberships)!.ThenInclude(x => x.Organisation);
        }

        var user = await ApplyRequiredInclusions(_appDbContext.Users)
            .GetByEmailOrDefault(emailUsername, cancellationToken);
        if (user is not null)
        {
            // Handles edge cases where there is a pending email that only changes in case.
            bool hasPendingEmailThatMatchesCase =
                user.PendingEmail.TryGetData(
                        _dateTimeProvider.GetUtcNow(),
                        _accountRecoveryOptions.PendingEmailChangeTimeout
                    )
                    .TryGetSuccessValue(out var data)
                && data.Verified
                && string.Equals(
                    user.NormalisedPendingWorkEmail,
                    user.NormalisedWorkEmail,
                    StringComparison.Ordinal
                );
            return new(user, FoundFromPendingEmail: hasPendingEmailThatMatchesCase);
        }
        var userWithPendingEmail = await ApplyRequiredInclusions(_appDbContext.Users)
            .GetByPendingEmailOrDefault(
                emailUsername,
                _dateTimeProvider.GetUtcNow(),
                _accountRecoveryOptions.PendingEmailChangeTimeout,
                cancellationToken,
                includeExpiredPendingEmail: true
            );
        return userWithPendingEmail is not null ? new(userWithPendingEmail, true) : null;
    }

    private static CognitoUsername CreateDummyUsername(string email)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(email);
        byte[] hash = SHA256.HashData(bytes);
        var hashString = Convert.ToHexString(hash).Substring(0, 32);

        return CognitoUsername.Parse(hashString);
    }

    // Each sign-in clears the selected organisation, then selects it again only when there is
    // just one to choose. If the flag is left null (for users with multiple memberships), they
    // are routed to the organisation picker page.
    private async Task ResetCurrentOrganisation(User user, CancellationToken cancellationToken)
    {
        user.ResetCurrentOrganisation();
        await _appDbContext.SaveChangesAsync(cancellationToken);

        int? soleOrganisationId = user.FindSoleSelectableOrganisationId();
        if (soleOrganisationId.HasValue)
        {
            user.TryUpdateCurrentOrganisation(soleOrganisationId.Value);
            await _appDbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed record UserLookupResult(User User, bool FoundFromPendingEmail);

    // SMS setup may have been abandoned part-way, leaving an unconfirmed number enabled. Not best
    // effort: signing in would complete setup and make that number a permanent factor.
    private async Task RemoveUnconfirmedPhoneNumber(User user)
    {
        if (user.CanSetupMfa)
        {
            await _identityService.RemoveMfaPhoneNumber(
                user.CognitoUsername,
                CancellationToken.None
            );
        }
    }

    // Best effort: the user is already authenticated, so a failure here shouldn't fail sign-in.
    private async Task<bool> ApplyTotpMfaPreferenceAsync(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await _identityService.SetUserMfaPreference(
                cognitoUsername,
                new MfaOptions() { AuthenticatorAppEnabled = true },
                cancellationToken
            );
            return true;
        }
        catch (AmazonServiceException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
        catch (AmazonClientException ex)
        {
            LogMfaPreferenceUpdateFailed(ex);
            return false;
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "An error occurred whilst updating the user's MFA preference."
    )]
    private partial void LogMfaPreferenceUpdateFailed(Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to delete the user's step-up token during sign-out."
    )]
    private partial void LogStepUpTokenDeletionFailed(Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Timed out after {TimeoutSeconds}s deleting the user's step-up token during sign-out."
    )]
    private partial void LogStepUpTokenDeletionTimedOut(Exception exception, double timeoutSeconds);
}
