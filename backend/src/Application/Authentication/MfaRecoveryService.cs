using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Authentication;

internal sealed partial class MfaRecoveryService : IMfaRecoveryService
{
    private readonly AppDbContext _appDbContext;
    private readonly PasswordSignInTracker _passwordSignInTracker;
    private readonly IIdentityService _identityService;
    private readonly MfaAuditWriter _mfaAuditWriter;
    private readonly IMfaResetLinkCreator _mfaResetLinkCreator;
    private readonly IEmailService _emailService;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly AccountRecoveryOptions _options;
    private readonly ILogger<MfaRecoveryService> _logger;

    public MfaRecoveryService(
        AppDbContext appDbContext,
        PasswordSignInTracker passwordSignInTracker,
        IIdentityService identityService,
        MfaAuditWriter mfaAuditWriter,
        IMfaResetLinkCreator mfaResetLinkCreator,
        IEmailService emailService,
        IDateTimeProvider dateTimeProvider,
        IOptions<AccountRecoveryOptions> options,
        ILogger<MfaRecoveryService> logger
    )
    {
        _appDbContext = appDbContext;
        _passwordSignInTracker = passwordSignInTracker;
        _identityService = identityService;
        _mfaAuditWriter = mfaAuditWriter;
        _mfaResetLinkCreator = mfaResetLinkCreator;
        _emailService = emailService;
        _dateTimeProvider = dateTimeProvider;
        _options = options.Value;
        _logger = logger;
    }

    // Pads every outcome to the same minimum, so timing does not reveal whether the account exists.
    public Task RequestMfaReset(
        RequestMfaResetCommand command,
        CancellationToken cancellationToken
    ) =>
        Task.WhenAll(
            Task.Delay(_options.MfaResetMinimumDuration, cancellationToken),
            ProcessMfaResetRequest(command, cancellationToken)
        );

    private async Task ProcessMfaResetRequest(
        RequestMfaResetCommand command,
        CancellationToken cancellationToken
    )
    {
        User? user = await _appDbContext
            .Users.AsNoTracking()
            .Include(x => x.UserOrgMemberships)
            .GetByEmailOrDefault(command.Email, cancellationToken);

        if (user is null)
        {
            return;
        }

        bool userHasFullyVerifiedPassword = await _passwordSignInTracker.IsPasswordFullyVerified(
            user.Id,
            cancellationToken
        );
        if (!user.HasEnabledMembership() || !userHasFullyVerifiedPassword)
        {
            return;
        }

        string? token = await TryIssueToken(user);
        if (token is not null)
        {
            await SendMfaResetEmail(user, token);
        }
    }

    // A failure is only logged: surfacing it would reveal that the account exists.
#pragma warning disable CA1031 // Do not catch general exception types
    private async Task<string?> TryIssueToken(User user)
    {
        try
        {
            return await IssueToken(user);
        }
        catch (Exception ex)
        {
            LogMfaResetTokenFailed(ex, user.Id);
            return null;
        }
    }
#pragma warning restore CA1031

    public async Task<Result<CompleteMfaResetError>> CompleteMfaReset(
        CompleteMfaResetCommand command,
        CancellationToken cancellationToken
    )
    {
        // Checked before the password, so passwords cannot be tested without a live link.
        string tokenHash = UserMfaResetToken.Hash(command.Token);
        IQueryable<UserMfaResetToken> tokensToCheck = GetLiveTokens(tokenHash);
        UserMfaResetToken? liveToken = await tokensToCheck
            .AsNoTracking()
            .Include(x => x.User)
                .ThenInclude(x => x!.UserOrgMemberships)
            .SingleOrDefaultAsync(cancellationToken);
        if (liveToken?.User is not { } user || !user.HasEnabledMembership())
        {
            return Result<CompleteMfaResetError>.Err(new CompleteMfaResetError.InvalidLink());
        }

        // Otherwise mailbox access alone would be enough: request a link, then reset the password.
        // Throws if the lookup fails, so a live link is not reported as invalid.
        bool userHasFullyVerifiedPassword = await _passwordSignInTracker.CheckPasswordFullyVerified(
            user.Id,
            cancellationToken
        );
        if (!userHasFullyVerifiedPassword)
        {
            return Result<CompleteMfaResetError>.Err(new CompleteMfaResetError.InvalidLink());
        }

        CompleteMfaResetError? passwordError = await VerifyPassword(
            user.CognitoUsername,
            command.Password,
            cancellationToken
        );
        if (passwordError is not null)
        {
            return Result<CompleteMfaResetError>.Err(passwordError);
        }

        // Not cancellable from here: the link is used up, so a dropped request must not stop the reset.
        bool consumed = await TryConsumeToken(user.Id, tokenHash);
        if (!consumed)
        {
            return Result<CompleteMfaResetError>.Err(new CompleteMfaResetError.InvalidLink());
        }

        return await ResetMfaOrRestoreToken(user, liveToken);
    }

    private async Task<bool> TryConsumeToken(int userId, string tokenHash)
    {
        // Rechecks the sign-in, as the password just verified may have been set since the first check.
        // Must match PasswordSignInAttempt.CompletedSignInAfter.
        IQueryable<UserMfaResetToken> tokensToConsume = GetLiveTokens(tokenHash)
            .Where(x =>
                x.UserId == userId
                && x.User!.PasswordSignInAttempts.Any(a =>
                    a.PasswordCheckPassedAt != null
                    && a.MfaCompletedAt != null
                    && (
                        x.User.PasswordChangedAt == null
                        || (
                            a.PasswordCheckPassedAt > x.User.PasswordChangedAt
                            && a.MfaCompletedAt > x.User.PasswordChangedAt
                        )
                    )
                )
            );
        // Expired rather than deleted, so a restore can tell if it was revoked or replaced since.
        int consumed = await tokensToConsume.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.ExpiresAt, x => x.IssuedAt),
            CancellationToken.None
        );
        return consumed > 0;
    }

    private async Task<Result<CompleteMfaResetError>> ResetMfaOrRestoreToken(
        User user,
        UserMfaResetToken token
    )
    {
        bool mfaReset;
        try
        {
            mfaReset = await RevokeSessionsAndResetMfa(user);
        }
        catch (Exception)
        {
            // Safe even if Cognito was partly updated: the reset can be repeated.
            await TryRestoreToken(token);
            throw;
        }

        await TryDeleteTokens(user.Id);

        if (!mfaReset)
        {
            LogMfaResetCognitoUserNotFound(user.Id);
            return Result<CompleteMfaResetError>.Err(new CompleteMfaResetError.InvalidLink());
        }

        await _mfaAuditWriter.TryAddMfaResetAuditAsync(user.Id, user.Id, completed: true);
        await SendMfaResetCompletedEmail(user);

        return Result<CompleteMfaResetError>.Ok();
    }

    // Not cancellable: the link is already used up.
    private async Task<bool> RevokeSessionsAndResetMfa(User user)
    {
        // Before Cognito, so a failure part-way through cannot leave old sessions alive.
        await _appDbContext.RevokeIssuedTokens(
            user.Id,
            _dateTimeProvider.GetUtcNow(),
            CancellationToken.None,
            keepMfaResetToken: true
        );

        return await ResetCognitoMfa(user);
    }

    private async Task<bool> ResetCognitoMfa(User user)
    {
        try
        {
            return await _identityService.ResetUserMfa(
                user.CognitoUsername,
                CancellationToken.None
            );
        }
        catch
        {
            // The reset is several Cognito calls, so some may already have taken effect.
            await _mfaAuditWriter.TryAddMfaResetAuditAsync(user.Id, user.Id, completed: false);
            throw;
        }
    }

    private IQueryable<UserMfaResetToken> GetLiveTokens(string tokenHash)
    {
        DateTime now = _dateTimeProvider.GetUtcNow();
        return _appDbContext.UserMfaResetTokens.Where(x =>
            x.TokenHash == tokenHash && x.ExpiresAt > now
        );
    }

    // Null when the password is correct.
    private async Task<CompleteMfaResetError?> VerifyPassword(
        CognitoUsername cognitoUsername,
        string password,
        CancellationToken cancellationToken
    )
    {
        IdentityAuthenticationResult result;
        try
        {
            result = await _identityService.InitiateAuthentication(
                cognitoUsername,
                password,
                preferredMfaMethod: null,
                cancellationToken
            );
        }
        catch (Exception ex) when (ex is TooManyRequestsException or LimitExceededException)
        {
            return new CompleteMfaResetError.TooManyRequests();
        }
        catch (Exception ex)
            when (ex
                    is PasswordResetRequiredException
                        or UserNotConfirmedException
                        or UserNotFoundException
            )
        {
            return new CompleteMfaResetError.IncorrectPassword();
        }

        return await result.Match(
            onOk: async credentials =>
            {
                // Only the password was being checked, so never leave this session live.
                await _identityService.RevokeRefreshToken(
                    credentials.RefreshToken,
                    CancellationToken.None
                );
                return (CompleteMfaResetError?)null;
            },
            onErr: error =>
                Task.FromResult<CompleteMfaResetError?>(
                    error is IdentityAuthenticationError.Challenge
                        ? null
                        : new CompleteMfaResetError.IncorrectPassword()
                )
        );
    }

    // Null when the user's email has changed since they were read, as the link would go to the old one.
    private async Task<string?> IssueToken(User user)
    {
        string token = VerificationTokenGenerator.Generate();
        string tokenHash = UserMfaResetToken.Hash(token);
        DateTime issuedAt = _dateTimeProvider.GetUtcNow();
        DateTime expiresAt = issuedAt + _options.MfaResetTokenLifetime;

        // Upsert, so concurrent requests cannot conflict: the last token issued is the live one.
        // The lock waits for any email change in progress, then rechecks the email.
        int issued = await _appDbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO ukps.user_mfa_reset_token (user_id, token_hash, issued_at, expires_at)
            SELECT id, {tokenHash}, {issuedAt}, {expiresAt}
            FROM ukps.app_user
            WHERE id = {user.Id} AND work_email = {user.WorkEmail}
            FOR SHARE
            ON CONFLICT (user_id) DO UPDATE
            SET token_hash = EXCLUDED.token_hash, issued_at = EXCLUDED.issued_at, expires_at = EXCLUDED.expires_at
            """,
            CancellationToken.None
        );

        return issued == 0 ? null : token;
    }

    // Any earlier link has already been replaced, so a dropped request must not stop this email.
    // A failure is only logged: surfacing it would reveal that the account exists.
#pragma warning disable CA1031 // Do not catch general exception types
    private async Task SendMfaResetEmail(User user, string token)
    {
        try
        {
            await _emailService.SendEmail(
                new SendEmailCommand()
                {
                    RecipientAddress = user.WorkEmail,
                    PersonIdentifier = user.CognitoUsername,
                    Email = new MfaResetRequestEmail()
                    {
                        MfaResetLink = _mfaResetLinkCreator.GetMfaResetLink(token),
                        ExpiryTimespan = _options.MfaResetTokenLifetime,
                    },
                },
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            LogMfaResetEmailFailed(ex, user.Id);
        }
    }

    private async Task SendMfaResetCompletedEmail(User user)
    {
        try
        {
            await _emailService.SendEmail(
                new SendEmailCommand()
                {
                    RecipientAddress = user.WorkEmail,
                    PersonIdentifier = user.CognitoUsername,
                    Email = new MfaResetCompletedEmail(),
                },
                CancellationToken.None
            );
        }
        catch (Exception ex)
        {
            LogMfaResetCompletedEmailFailed(ex, user.Id);
        }
    }

    // A failure is only logged, so it does not hide why the reset failed.
    private async Task TryRestoreToken(UserMfaResetToken token)
    {
        try
        {
            // Matches nothing if the link was revoked or a newer one was requested in the meantime.
            await _appDbContext
                .UserMfaResetTokens.Where(x =>
                    x.UserId == token.UserId && x.TokenHash == token.TokenHash
                )
                .ExecuteUpdateAsync(
                    s => s.SetProperty(x => x.ExpiresAt, token.ExpiresAt),
                    CancellationToken.None
                );
        }
        catch (Exception ex)
        {
            LogMfaResetTokenRestoreFailed(ex, token.UserId);
        }
    }

    // A failure is only logged: MFA has already been reset and the used link has expired.
    private async Task TryDeleteTokens(int userId)
    {
        try
        {
            await _appDbContext
                .UserMfaResetTokens.Where(x => x.UserId == userId)
                .ExecuteDeleteAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogMfaResetTokenDeleteFailed(ex, userId);
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to issue an MFA reset token for user {UserId}."
    )]
    private partial void LogMfaResetTokenFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to restore the MFA reset token for user {UserId}."
    )]
    private partial void LogMfaResetTokenRestoreFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to delete the MFA reset tokens for user {UserId}."
    )]
    private partial void LogMfaResetTokenDeleteFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send the MFA reset request email for user {UserId}."
    )]
    private partial void LogMfaResetEmailFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to send the MFA reset completed email for user {UserId}."
    )]
    private partial void LogMfaResetCompletedEmailFailed(Exception ex, int userId);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Could not reset MFA for user {UserId} because they do not exist in Cognito."
    )]
    private partial void LogMfaResetCognitoUserNotFound(int userId);
}
