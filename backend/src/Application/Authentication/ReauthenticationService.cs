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
    private readonly CurrentDbUserEntityService _currentDbUserEntityService;
    private readonly AppDbContext _appDbContext;
    private readonly PasswordSignInTracker _passwordSignInTracker;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ReauthenticationOptions _options;
    private readonly ILogger<ReauthenticationService> _logger;

    public ReauthenticationService(
        IIdentityService identityService,
        ICurrentUserInfoService currentUserInfoService,
        AppDbContext appDbContext,
        PasswordSignInTracker passwordSignInTracker,
        CurrentDbUserEntityService currentDbUserEntityService,
        IDateTimeProvider dateTimeProvider,
        IOptions<ReauthenticationOptions> options,
        ILogger<ReauthenticationService> logger
    )
    {
        _identityService = identityService;
        _currentUserInfoService = currentUserInfoService;
        _appDbContext = appDbContext;
        _passwordSignInTracker = passwordSignInTracker;
        _currentDbUserEntityService = currentDbUserEntityService;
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

        CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

        // Before Cognito signs in: a failure afterwards would skip revoking an unchallenged session.
        User user = await _currentDbUserEntityService.GetCurrentUser(cancellationToken);

        // Cognito's challenge, not AdminGetUser's UserMFASettingList, decides whether the user
        // has an MFA method. A TOTP device enrolled through the sign-in MFA_SETUP challenge never
        // appears in UserMFASettingList, yet Cognito still challenges for it. The pool requires
        // MFA, so a user with no method gets MFA_SETUP (refused below) rather than being signed in.
        InitiatedAuthenticationResult result;
        try
        {
            IdentityAuthenticationResult identityResult =
                await _identityService.InitiateAuthentication(
                    username,
                    command.Password,
                    command.Preference,
                    cancellationToken
                );

            result = identityResult.ToInitiatedAuthenticationResult(
                new()
                {
                    CanSelfResetMfa =
                        identityResult.IsMfaChallenge()
                        && await _passwordSignInTracker.IsPasswordFullyVerified(user.Id),
                }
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

        IdentityAuthenticationResult result;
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
            onOk: credentials => CompleteVerifiedReauthentication(username, credentials),
            onErr: _ =>
                Task.FromResult(
                    CompleteReauthenticationResult.Err(
                        new CompleteReauthenticationError.InvalidCode()
                    )
                )
        );
    }

    private async Task<CompleteReauthenticationResult> CompleteVerifiedReauthentication(
        CognitoUsername username,
        AuthenticationCredentialsDto credentials
    )
    {
        // The user already has a session; the one Cognito just created is never used.
        await _identityService.RevokeRefreshToken(credentials.RefreshToken, CancellationToken.None);
        // Not cancellable: the Cognito session and code are already used up.
        return await IssueStepUpToken(username, CancellationToken.None) is { } token
            ? CompleteReauthenticationResult.Ok(token)
            : CompleteReauthenticationResult.Err(new CompleteReauthenticationError.InvalidCode());
    }

    public async Task<bool> IsStepUpTokenValid(
        string? stepUpToken,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(stepUpToken))
        {
            return false;
        }

        StoredStepUpToken? stored = await FindStoredStepUpToken(cancellationToken);

        return stored is not null && IsValid(stored, stepUpToken);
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

        StoredStepUpToken? stored = await FindStoredStepUpToken(cancellationToken);

        if (stored?.Token is not { ExpiresAt: { } storedExpiresAt } token)
        {
            return null;
        }

        bool isValid = IsValid(stored, stepUpToken);

        // Use up the token we read whatever the outcome, so a token is presented at most once and
        // a wrong guess burns the real one. Only the expiry is cleared: the hash stays to mark
        // which token was used, so Restore and Clear can tell it from one issued since. If no row
        // matches, another request consumed or replaced the token first.
        int cleared = await _appDbContext
            .UserStepUpTokens.Where(x =>
                x.UserId == token.UserId
                && x.TokenHash == token.TokenHash
                && x.ExpiresAt == storedExpiresAt
            )
            // Not cancellable: a cancel after the commit would lose the token with nothing to restore.
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.ExpiresAt, (DateTime?)null),
                CancellationToken.None
            );

        if (cleared == 0)
        {
            LogStepUpTokenConsumptionConflict();
            return null;
        }

        return isValid
            ? new ConsumedStepUpToken(
                token.UserId,
                token.TokenHash,
                storedExpiresAt,
                stored.TokensValidAfter
            )
            : null;
    }

    public async Task<bool> RestoreStepUpToken(ConsumedStepUpToken consumed)
    {
        ArgumentNullException.ThrowIfNull(consumed);

        // Only while the consumed token is still the user's latest and still used up, so a token
        // issued since (the user re-authenticated) stands even if it too has been consumed.
        // Revoking sessions deletes the row, so a revocation is never undone; the TokensValidAfter
        // check is a backstop for that.
        int restored = await _appDbContext
            .UserStepUpTokens.Where(x =>
                x.UserId == consumed.UserId
                && x.TokenHash == consumed.TokenHash
                && x.ExpiresAt == null
                && _appDbContext.Users.Any(u =>
                    u.Id == x.UserId && u.TokensValidAfter == consumed.TokensValidAfter
                )
            )
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.ExpiresAt, (DateTime?)consumed.ExpiresAt),
                CancellationToken.None
            );

        if (restored == 0)
        {
            LogStepUpTokenRestoreSkipped();
            return false;
        }

        return true;
    }

    public async Task ClearStepUpToken(ConsumedStepUpToken consumed)
    {
        ArgumentNullException.ThrowIfNull(consumed);

        // Only the token the action started with, so one issued since stands.
        await _appDbContext
            .UserStepUpTokens.Where(x =>
                x.UserId == consumed.UserId && x.TokenHash == consumed.TokenHash
            )
            .ExecuteDeleteAsync(CancellationToken.None);
    }

    private sealed record StoredStepUpToken(UserStepUpToken Token, DateTime? TokensValidAfter);

    private async Task<StoredStepUpToken?> FindStoredStepUpToken(
        CancellationToken cancellationToken
    )
    {
        CognitoUsername username = _currentUserInfoService.GetCurrentCognitoUsername();

        return await _appDbContext
            .UserStepUpTokens.AsNoTracking()
            .Join(
                _appDbContext.Users.Where(u => u.CognitoUsername == username),
                t => t.UserId,
                u => u.Id,
                (t, u) => new StoredStepUpToken(t, u.TokensValidAfter)
            )
            .SingleOrDefaultAsync(cancellationToken);
    }

    private bool IsValid(StoredStepUpToken stored, string stepUpToken) =>
        stored.Token.IsValid(
            Hash(stepUpToken),
            _dateTimeProvider.GetUtcNow(),
            stored.TokensValidAfter,
            _currentUserInfoService.GetCurrentSessionId(),
            _currentUserInfoService.GetCurrentSessionAuthenticatedAt()
        );

    // Null when the current session was revoked or has no ID to bind the token to.
    private async Task<StepUpTokenDto?> IssueStepUpToken(
        CognitoUsername username,
        CancellationToken cancellationToken
    )
    {
        if (_currentUserInfoService.GetCurrentSessionId() is not { } sessionId)
        {
            LogStepUpTokenIssueRefused();
            return null;
        }

        string token = VerificationTokenGenerator.Generate();
        DateTime issuedAt = _dateTimeProvider.GetUtcNow();
        DateTime expiresAt = issuedAt + _options.StepUpTokenLifetime;

        string tokenHash = Hash(token);
        DateTime? authenticatedAt = _currentUserInfoService.GetCurrentSessionAuthenticatedAt();

        // Upsert: only one token is live per user, so concurrent completions simply leave the last
        // token issued live. Skipped if this session was revoked mid-verification, so it cannot
        // overwrite a valid token from a newer session (mirrors UserStepUpToken.IsValid).
        int updated = await _appDbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_step_up_token (user_id, token_hash, expires_at, issued_at, session_id)
            SELECT id, {tokenHash}, {expiresAt}, {issuedAt}, {sessionId.Value} FROM ukps.app_user
            WHERE cognito_username = {username.Value}
              AND (tokens_valid_after IS NULL OR tokens_valid_after < {authenticatedAt})
            ON CONFLICT (user_id) DO UPDATE
            SET token_hash = EXCLUDED.token_hash, expires_at = EXCLUDED.expires_at, issued_at = EXCLUDED.issued_at, session_id = EXCLUDED.session_id
            """,
            cancellationToken
        );
        if (updated == 0)
        {
            LogStepUpTokenIssueRefused();
            return null;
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
        Level = LogLevel.Warning,
        Message = "Refused to issue a step-up token because the user's session was revoked during re-authentication or has no ID."
    )]
    private partial void LogStepUpTokenIssueRefused();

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
