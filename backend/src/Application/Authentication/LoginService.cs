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
    private readonly IIdentityService _identityService;
    private readonly IUserService _userService;
    private readonly MfaAuditWriter _mfaAuditWriter;
    private readonly PasswordChangeTracker _passwordChangeTracker;
    private readonly AppDbContext _appDbContext;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly AccountRecoveryOptions _accountRecoveryOptions;
    private readonly ILogger<LoginService> _logger;

    public LoginService(
        IIdentityService identityService,
        IUserService userService,
        MfaAuditWriter mfaAuditWriter,
        PasswordChangeTracker passwordChangeTracker,
        AppDbContext appDbContext,
        IEmailService emailService,
        IDateTimeProvider dateTimeProvider,
        IOptions<AccountRecoveryOptions> accountRecoveryOptions,
        ILogger<LoginService> logger
    )
    {
        _identityService = identityService;
        _userService = userService;
        _mfaAuditWriter = mfaAuditWriter;
        _passwordChangeTracker = passwordChangeTracker;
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

        DateTime passwordCheckStartedAt = _dateTimeProvider.GetUtcNow();
        InitiateAuthenticationResult result = await _identityService.InitiateAuthentication(
            lookupResult.User.CognitoUsername,
            request.Password,
            request.Preference,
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
            return await StartMultiFactorAuthenticationSetup(
                lookupResult.User,
                setupChallenge,
                passwordCheckStartedAt,
                cancellationToken
            );
        }

        if (result.IsErr && result.Error is InitiateAuthenticationError.Challenge challenge)
        {
            await RecordPasswordVerified(
                lookupResult.User,
                challenge.AuthenticationSession,
                passwordCheckStartedAt
            );
        }

        return await HandlePostAuthentication(
            result,
            lookupResult,
            () =>
                _appDbContext.MarkSignedInIfCurrentPassword(
                    lookupResult.User,
                    passwordCheckStartedAt,
                    cancellationToken
                ),
            cancellationToken
        );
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

        // Verified: authenticator registered in Cognito, so finish regardless of client cancel.
        // Audit only once Cognito confirms the MFA preference.
        if (await ApplyTotpMfaPreferenceAsync(user.CognitoUsername, CancellationToken.None))
        {
            await _mfaAuditWriter.TryAddMfaUpdatedAuditAsync(
                user.CognitoUsername,
                MfaMethod.AuthenticatorApp
            );
        }

        return await HandlePostAuthentication(
            InitiateAuthenticationResult.Ok(credentials),
            lookupResult,
            () =>
                _appDbContext.MarkSignedInIfCurrentPasswordSession(
                    lookupResult.User,
                    command.AuthenticationSession,
                    cancellationToken
                ),
            cancellationToken
        );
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

        var result = await _identityService.RespondToMultiFactorAuthenticationChallenge(
            lookupResult.User.CognitoUsername,
            command.AuthenticationSession,
            command.Code,
            command.MfaMethod,
            cancellationToken
        );

        return await HandlePostAuthentication(
            result,
            lookupResult,
            () =>
                _appDbContext.MarkSignedInIfCurrentPasswordSession(
                    lookupResult.User,
                    command.AuthenticationSession,
                    cancellationToken
                ),
            cancellationToken
        );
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
        if (user is null)
        {
            return await _identityService.ConfirmNewPassword(
                CreateDummyUsername(command.Email),
                command.ConfirmationCode,
                command.NewPassword,
                cancellationToken
            );
        }

        // Cancelling would leave it unknown whether Cognito changed the password.
        var (result, changeId) = await _passwordChangeTracker.Track(
            user.Id,
            () =>
                _identityService.ConfirmNewPassword(
                    user.CognitoUsername,
                    command.ConfirmationCode,
                    command.NewPassword,
                    CancellationToken.None
                ),
            cancellationToken
        );

        if (result.IsErr)
        {
            return result;
        }

        // The password has already changed, so a dropped request must not skip recording it, and
        // a failed save must not stop the security email. The change then stays pending, which
        // the next sign-in with the new password settles.
        try
        {
            await _appDbContext.RecordPasswordChanged(
                user.Id,
                changeId,
                _dateTimeProvider.GetUtcNow(),
                CancellationToken.None
            );
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogPasswordChangeNotRecorded(ex, user.Id);
        }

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

    public Task SignOut(string refreshToken, CancellationToken cancellationToken)
    {
        return string.IsNullOrWhiteSpace(refreshToken)
            ? Task.CompletedTask
            : _identityService.RevokeRefreshToken(refreshToken, cancellationToken);
    }

    private async Task<InitiateAuthenticationResult> HandlePostAuthentication(
        InitiateAuthenticationResult result,
        UserLookupResult userLookupResult,
        Func<Task> markSignedInIfCurrentPassword,
        CancellationToken cancellationToken
    )
    {
        if (result.IsErr)
        {
            return result;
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
        await markSignedInIfCurrentPassword();
        userLookupResult.User.RecordSignIn(now);

        await ResetCurrentOrganisation(userLookupResult.User, cancellationToken);

        return result;
    }

    private async Task<InitiateAuthenticationResult> StartMultiFactorAuthenticationSetup(
        User user,
        InitiateAuthenticationError.Challenge challenge,
        DateTime passwordCheckStartedAt,
        CancellationToken cancellationToken
    )
    {
        AssociateSoftwareTokenResult association = await _identityService.AssociateSoftwareToken(
            new SessionIdentifier.AuthenticationSession(challenge.AuthenticationSession),
            cancellationToken
        );
        await RecordPasswordVerified(
            user,
            association.AuthenticationSession,
            passwordCheckStartedAt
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

    // Cognito has already accepted the password, so a failed save must not fail the sign-in: it
    // only stops this attempt counting as a sign-in with the current password.
#pragma warning disable CA1031
    private async Task RecordPasswordVerified(
        User user,
        string authenticationSession,
        DateTime checkStartedAt
    )
    {
        try
        {
            await _appDbContext.RecordPasswordSession(
                user,
                authenticationSession,
                checkStartedAt,
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            LogPasswordVerifiedNotRecorded(ex, user.Id);
        }
    }
#pragma warning restore CA1031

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
        Message = "Failed to record the password change for user {UserId}."
    )]
    private partial void LogPasswordChangeNotRecorded(Exception exception, int userId);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Failed to record the accepted password for user {UserId}."
    )]
    private partial void LogPasswordVerifiedNotRecorded(Exception exception, int userId);
}
