using System.Security.Cryptography;
using System.Text;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

// Re-authentication reuses the sign-in flow (AdminInitiateAuth, then AdminRespondToAuthChallenge)
// for the signed-in user, but deliberately bypasses LoginService: it is not a sign-in, so it must
// not record one or reset the current organisation. The tokens Cognito issues on success are
// thrown away; the step-up token is the only thing handed back.
internal sealed partial class ReauthenticationService : IReauthenticationService
{
    private readonly IIdentityService _identityService;
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private readonly AppDbContext _appDbContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ReauthenticationOptions _options;
    private readonly ILogger<ReauthenticationService> _logger;

    public ReauthenticationService(
        IIdentityService identityService,
        ICurrentUserInfoService currentUserInfoService,
        AppDbContext appDbContext,
        IDateTimeProvider dateTimeProvider,
        IOptions<ReauthenticationOptions> options,
        ILogger<ReauthenticationService> logger
    )
    {
        _identityService = identityService;
        _currentUserInfoService = currentUserInfoService;
        _appDbContext = appDbContext;
        _dateTimeProvider = dateTimeProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<StartReauthenticationResult> Start(
        StartReauthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        // Always the signed-in user: the username is never taken from the request.
        CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

        // Cognito's challenge, not AdminGetUser's UserMFASettingList, decides whether the user
        // has an MFA method. A TOTP device enrolled through the sign-in MFA_SETUP challenge never
        // appears in UserMFASettingList, yet Cognito still challenges for it. The pool requires
        // MFA, so a user with no method gets MFA_SETUP (refused below) rather than being signed in.
        InitiatedAuthenticationResult result;
        try
        {
            result = await _identityService.InitiateAuthentication(
                username,
                command.Password,
                command.Preference,
                cancellationToken
            );
        }
        catch (Exception ex) when (ToStartError(ex) is { } error)
        {
            return StartReauthenticationResult.Err(error);
        }

        return await result.Match(
            onOk: FailClosedOnUnchallengedSignIn,
            onErr: error => Task.FromResult(ToStartResult(error))
        );
    }

    public async Task<CompleteReauthenticationResult> Complete(
        CompleteReauthenticationCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);

        if (
            command.ChallengeType
            is not (
                UkpsChallengeType.MultiFactorAuthenticationRequired
                or UkpsChallengeType.SmsMultiFactorAuthenticationRequired
            )
        )
        {
            return CompleteReauthenticationResult.Err(
                new CompleteReauthenticationError.InvalidCode()
            );
        }

        CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

        InitiatedAuthenticationResult result;
        try
        {
            // Answer the challenge Start was given rather than working it out again from
            // AdminGetUser, which misses TOTP devices enrolled through MFA_SETUP. Cognito checks
            // the session against USERNAME, so a session started by another user cannot be
            // completed here.
            result = await _identityService.RespondToMultiFactorAuthenticationChallenge(
                username,
                command.AuthenticationSession,
                command.Code,
                command.ChallengeType == UkpsChallengeType.SmsMultiFactorAuthenticationRequired
                    ? MfaMethod.Sms
                    : MfaMethod.AuthenticatorApp,
                cancellationToken
            );
        }
        catch (Exception ex) when (ToCompleteError(ex) is { } error)
        {
            return CompleteReauthenticationResult.Err(error);
        }

        return await result.Match(
            onOk: async credentials =>
            {
                // The user already has a session; the one Cognito just created is never used.
                await _identityService.RevokeRefreshToken(
                    credentials.RefreshToken,
                    CancellationToken.None
                );
                // Not cancellable: the Cognito session and code are already used up.
                return CompleteReauthenticationResult.Ok(
                    await IssueStepUpToken(username, CancellationToken.None)
                );
            },
            onErr: _ =>
                Task.FromResult(
                    CompleteReauthenticationResult.Err(
                        new CompleteReauthenticationError.InvalidCode()
                    )
                )
        );
    }

    public async Task<ConsumedStepUpToken?> TryConsumeStepUpToken(
        string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(stepUpToken))
        {
            return null;
        }

        CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

        // Read without tracking, so a stale copy of the user is never left in the context.
        User? user = await _appDbContext
            .Users.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CognitoUsername == username, cancellationToken);

        if (
            user is null
            || user.StepUpTokenHash is not { } storedHash
            || user.StepUpTokenExpiresAt is not { } storedExpiresAt
        )
        {
            return null;
        }

        bool isValid = user.IsStepUpTokenValid(Hash(stepUpToken), _dateTimeProvider.GetUtcNow());

        // Use up the token we read whatever the outcome, so a token is presented at most once and
        // a wrong guess burns the real one. Only the expiry is cleared: the hash stays to mark
        // which token was used, so Restore and Clear can tell it from one issued since. The
        // update is conditional on the stored token rather than the row version, so unrelated
        // changes to the user do not refuse a valid token; if no row matches, another request
        // consumed or replaced the token first.
        int cleared = await _appDbContext
            .Users.Where(x =>
                x.Id == user.Id
                && x.StepUpTokenHash == storedHash
                && x.StepUpTokenExpiresAt == storedExpiresAt
            )
            // Not cancellable: a cancel after the commit would lose the token with nothing to restore.
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.StepUpTokenExpiresAt, (DateTime?)null),
                CancellationToken.None
            );

        if (cleared == 0)
        {
            LogStepUpTokenConsumptionConflict();
            return null;
        }

        return isValid
            ? new ConsumedStepUpToken(user.Id, storedHash, storedExpiresAt, user.TokensValidAfter)
            : null;
    }

    public async Task RestoreStepUpToken(ConsumedStepUpToken consumed)
    {
        ArgumentNullException.ThrowIfNull(consumed);

        // Only while the consumed token is still the user's latest and still used up, so a token
        // issued since (the user re-authenticated) stands even if it too has been consumed. And
        // only if the user's sessions have not been revoked since (RevokeIssuedTokens moves
        // TokensValidAfter and clears the token), so a revocation is never undone.
        int restored = await _appDbContext
            .Users.Where(x =>
                x.Id == consumed.UserId
                && x.StepUpTokenHash == consumed.TokenHash
                && x.StepUpTokenExpiresAt == null
                && x.TokensValidAfter == consumed.TokensValidAfter
            )
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.StepUpTokenExpiresAt, (DateTime?)consumed.ExpiresAt),
                CancellationToken.None
            );

        if (restored == 0)
        {
            LogStepUpTokenRestoreSkipped();
        }
    }

    public async Task ClearStepUpToken(ConsumedStepUpToken consumed)
    {
        ArgumentNullException.ThrowIfNull(consumed);

        // Only the token the action started with, so one issued since stands.
        await _appDbContext
            .Users.Where(x => x.Id == consumed.UserId && x.StepUpTokenHash == consumed.TokenHash)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(x => x.StepUpTokenHash, (string?)null)
                        .SetProperty(x => x.StepUpTokenExpiresAt, (DateTime?)null),
                CancellationToken.None
            );
    }

    private async Task<StepUpTokenDto> IssueStepUpToken(
        CognitoUsername username,
        CancellationToken cancellationToken
    )
    {
        string token = VerificationTokenGenerator.Generate();
        DateTime expiresAt = _dateTimeProvider.GetUtcNow() + _options.StepUpTokenLifetime;

        string tokenHash = Hash(token);

        // A single-row UPDATE rather than load-and-save: the user's row version (xmin) changes
        // whenever anything else updates the user, and a step-up token must not fail to issue
        // because of that. Concurrent completions simply leave the last token issued live.
        int updated = await _appDbContext
            .Users.Where(x => x.CognitoUsername == username)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(x => x.StepUpTokenHash, tokenHash)
                        .SetProperty(x => x.StepUpTokenExpiresAt, (DateTime?)expiresAt),
                cancellationToken
            );
        if (updated != 1)
        {
            throw new InvalidOperationException(
                "Expected to issue a step-up token to exactly one user."
            );
        }

        return new StepUpTokenDto
        {
            StepUpToken = token,
            ExpiresAt = new DateTimeOffset(expiresAt, TimeSpan.Zero),
        };
    }

    // Backstop in case Cognito ever signs the user in without an MFA challenge (for example if
    // the pool stopped requiring MFA): the second factor was never proven. Fail closed, and
    // end the session Cognito just created even if the request has been cancelled.
    private async Task<StartReauthenticationResult> FailClosedOnUnchallengedSignIn(
        AuthenticationCredentialsDto credentials
    )
    {
        LogUnchallengedSignIn();
        await _identityService.RevokeRefreshToken(credentials.RefreshToken, CancellationToken.None);
        return StartReauthenticationResult.Err(
            new StartReauthenticationError.MultiFactorAuthenticationNotConfigured()
        );
    }

    private static StartReauthenticationResult ToStartResult(InitiateAuthenticationError error) =>
        error.Match(
            unauthorised: () =>
                StartReauthenticationResult.Err(new StartReauthenticationError.IncorrectPassword()),
            verificationRequired: () =>
                StartReauthenticationResult.Err(new StartReauthenticationError.IncorrectPassword()),
            pendingEmailExpired: () =>
                StartReauthenticationResult.Err(new StartReauthenticationError.IncorrectPassword()),
            challenge: challenge =>
                challenge.ChallengeType
                    is UkpsChallengeType.MultiFactorAuthenticationRequired
                        or UkpsChallengeType.SmsMultiFactorAuthenticationRequired
                    ? StartReauthenticationResult.Ok(
                        new ReauthenticationChallengeDto
                        {
                            ChallengeType = challenge.ChallengeType,
                            AuthenticationSession = challenge.AuthenticationSession,
                            AlternativeMfaMethods = challenge.AlternativeMfaMethods ?? [],
                        }
                    )
                    : StartReauthenticationResult.Err(
                        new StartReauthenticationError.MultiFactorAuthenticationNotConfigured()
                    )
        );

    // Cognito exceptions that are expected outcomes rather than faults. Anything else propagates.
    private static StartReauthenticationError? ToStartError(Exception ex) =>
        ex switch
        {
            TooManyRequestsException or LimitExceededException =>
                new StartReauthenticationError.TooManyRequests(),
            // Cognito will not accept this user's password as it stands. As with the other
            // non-success outcomes, the user is told only that re-authentication failed.
            PasswordResetRequiredException or UserNotConfirmedException or UserNotFoundException =>
                new StartReauthenticationError.IncorrectPassword(),
            _ => null,
        };

    private static CompleteReauthenticationError? ToCompleteError(Exception ex) =>
        ex switch
        {
            TooManyRequestsException or LimitExceededException or TooManyFailedAttemptsException =>
                new CompleteReauthenticationError.TooManyRequests(),
            // InvalidParameterException: a malformed session, or one started for another challenge.
            ExpiredCodeException
            or InvalidParameterException
            or PasswordResetRequiredException
            or UserNotConfirmedException
            or UserNotFoundException => new CompleteReauthenticationError.InvalidCode(),
            _ => null,
        };

    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Refused a step-up token because another request consumed or replaced it first."
    )]
    private partial void LogStepUpTokenConsumptionConflict();

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Did not restore a step-up token because another was issued or the user's sessions were revoked first."
    )]
    private partial void LogStepUpTokenRestoreSkipped();

    // An error, not a warning: if the revocation that follows also fails (it only logs), a
    // session the user never asked for stays live until its refresh token expires.
    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Cognito signed the user in without an MFA challenge during re-authentication. Revoking the new session."
    )]
    private partial void LogUnchallengedSignIn();
}
