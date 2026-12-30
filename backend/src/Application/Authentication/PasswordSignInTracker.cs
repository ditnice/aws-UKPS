using Microsoft.EntityFrameworkCore;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Authentication;

// Own context so unrelated pending changes on the request's context are never saved with it.
internal sealed partial class PasswordSignInTracker
{
    private const int MaxRetryCount = 3;
    private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromSeconds(3);

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<PasswordSignInTracker> _logger;

    public PasswordSignInTracker(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDateTimeProvider dateTimeProvider,
        ILogger<PasswordSignInTracker> logger
    )
    {
        _dbContextFactory = dbContextFactory;
        _dateTimeProvider = dateTimeProvider;
        _logger = logger;
    }

    // False when the lookup failed. Throws if cancelled.
    public Task<bool> IsPasswordFullyVerified(
        int userId,
        CancellationToken cancellationToken = default
    ) =>
        TryExecute(
            nameof(IsPasswordFullyVerified),
            userId,
            fallback: false,
            (context, ct) => QueryPasswordFullyVerified(context, userId, ct),
            cancellationToken
        );

    // Unlike IsPasswordFullyVerified, throws when the lookup failed.
    public Task<bool> CheckPasswordFullyVerified(int userId, CancellationToken cancellationToken) =>
        ExecuteWithRetry(
            (context, ct) => QueryPasswordFullyVerified(context, userId, ct),
            cancellationToken
        );

    // Tracking is best effort: by the time it runs Cognito has accepted the password or MFA code,
    // so a tracking failure or client cancel must not fail the sign-in. passwordCheckedAt must be
    // taken before the Cognito call, so a check racing a password change dates before the change.
    public Task TrackPasswordChecked(
        int userId,
        string authenticationSession,
        DateTime passwordCheckedAt
    ) =>
        TryExecute(
            nameof(TrackPasswordChecked),
            userId,
            fallback: (object?)null,
            async (context, ct) =>
            {
                DateTime? passwordChangedAt = await GetPasswordChangedAt(context, userId, ct);
                if (IsBeforePasswordChange(passwordCheckedAt, passwordChangedAt))
                {
                    return null;
                }

                bool hasCompletedAttempt = await context.PasswordSignInAttempts.AnyAsync(
                    x =>
                        x.UserId == userId
                        && x.PasswordCheckPassedAt != null
                        && x.MfaCompletedAt != null
                        && (
                            passwordChangedAt == null || x.PasswordCheckPassedAt > passwordChangedAt
                        ),
                    ct
                );
                if (hasCompletedAttempt)
                {
                    return null;
                }

                PasswordSignInAttempt? attempt = await FindAttempt(
                    context,
                    userId,
                    authenticationSession,
                    ct
                );
                if (attempt is null)
                {
                    attempt = new PasswordSignInAttempt { UserId = userId };
                    context.PasswordSignInAttempts.Add(attempt);
                }

                attempt.MarkPasswordChecked(authenticationSession, passwordCheckedAt);
                await context.SaveChangesAsync(ct);
                return null;
            }
        );

    // False when no password check passed in this session since the last password change, or
    // tracking failed.
    public Task<bool> TrackMfaCompleted(int userId, string authenticationSession) =>
        TryExecute(
            nameof(TrackMfaCompleted),
            userId,
            fallback: false,
            async (context, ct) =>
            {
                DateTime? passwordChangedAt = await GetPasswordChangedAt(context, userId, ct);
                PasswordSignInAttempt? attempt = await FindAttempt(
                    context,
                    userId,
                    authenticationSession,
                    ct
                );
                if (
                    attempt?.PasswordCheckPassedAt is not { } passwordCheckPassedAt
                    || IsBeforePasswordChange(passwordCheckPassedAt, passwordChangedAt)
                    || !attempt.MarkMfaCompleted(
                        authenticationSession,
                        _dateTimeProvider.GetUtcNow()
                    )
                )
                {
                    return false;
                }

                await context.SaveChangesAsync(ct);
                return true;
            }
        );

    // Runs after the password has changed, so is best effort and ignores cancellation. Records the
    // change before deleting, so attempts made with the old password stop counting even if the
    // delete fails. passwordChangedAt must be taken as soon as Cognito confirms the change: earlier
    // would let a racing old-password check count, later drops new-password checks in the gap.
    public async Task TrackPasswordChanged(int userId, DateTime passwordChangedAt)
    {
        await TryExecute(
            nameof(TrackPasswordChanged),
            userId,
            fallback: 0,
            async (context, ct) =>
            {
                int updated = await context
                    .Users.Where(x => x.Id == userId)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(x => x.PasswordChangedAt, passwordChangedAt),
                        ct
                    );
                return updated == 0
                    ? throw new InvalidOperationException($"User {userId} not found.")
                    : updated;
            }
        );

        await TryExecute(
            nameof(TrackPasswordChanged),
            userId,
            fallback: 0,
            (context, ct) =>
                context
                    .PasswordSignInAttempts.Where(x =>
                        x.UserId == userId
                        && (
                            x.PasswordCheckPassedAt == null
                            || x.PasswordCheckPassedAt <= passwordChangedAt
                        )
                    )
                    .ExecuteDeleteAsync(ct)
        );

        await TryExecute(
            nameof(TrackPasswordChanged),
            userId,
            fallback: 0,
            (context, ct) =>
                context.UserMfaResetTokens.Where(x => x.UserId == userId).ExecuteDeleteAsync(ct)
        );
    }

    private static async Task<bool> QueryPasswordFullyVerified(
        AppDbContext context,
        int userId,
        CancellationToken cancellationToken
    )
    {
        User user = await context
            .Users.AsNoTracking()
            .Include(x => x.PasswordSignInAttempts)
            .SingleAsync(x => x.Id == userId, cancellationToken);
        return user.PasswordSignInAttempts.Any(x => x.CompletedSignInAfter(user.PasswordChangedAt));
    }

    private static Task<DateTime?> GetPasswordChangedAt(
        AppDbContext context,
        int userId,
        CancellationToken cancellationToken
    ) =>
        context
            .Users.Where(x => x.Id == userId)
            .Select(x => x.PasswordChangedAt)
            .SingleAsync(cancellationToken);

    private static bool IsBeforePasswordChange(
        DateTime passwordCheckedAt,
        DateTime? passwordChangedAt
    ) => passwordChangedAt is { } changedAt && passwordCheckedAt <= changedAt;

    private static Task<PasswordSignInAttempt?> FindAttempt(
        AppDbContext context,
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    )
    {
        string sessionHash = PasswordSignInAttempt.Hash(authenticationSession);
        return context.PasswordSignInAttempts.FirstOrDefaultAsync(
            x => x.UserId == userId && x.SessionHash == sessionHash,
            cancellationToken
        );
    }

#pragma warning disable CA1031
    private async Task<T> TryExecute<T>(
        string operationName,
        int userId,
        T fallback,
        Func<AppDbContext, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await ExecuteWithRetry(operation, cancellationToken);
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested
            )
        {
            LogTrackingFailed(ex, operationName, userId);
            return fallback;
        }
    }
#pragma warning restore CA1031

    // Retries transient Postgres failures with exponential back-off and jitter. Also retries
    // concurrent writes to the same session's row: a duplicate insert or an xmin conflict reruns
    // the read-modify-write against the row the other request saved.
    private async Task<T> ExecuteWithRetry<T>(
        Func<AppDbContext, CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken
    )
    {
        await using AppDbContext context = await _dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        var strategy = new RetryingExecutionStrategy(context);

        return await strategy.ExecuteAsync(
            async ct =>
            {
                // Drop entities tracked by a failed attempt so each retry starts clean.
                context.ChangeTracker.Clear();
                return await operation(context, ct);
            },
            cancellationToken
        );
    }

    private sealed class RetryingExecutionStrategy : NpgsqlRetryingExecutionStrategy
    {
        public RetryingExecutionStrategy(DbContext context)
            : base(
                context,
                PasswordSignInTracker.MaxRetryCount,
                PasswordSignInTracker._maxRetryDelay,
                [PostgresErrorCodes.UniqueViolation]
            ) { }

        protected override bool ShouldRetryOn(Exception? exception) =>
            exception is DbUpdateConcurrencyException || base.ShouldRetryOn(exception);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Password sign-in tracking {Operation} failed for user {UserId}."
    )]
    private partial void LogTrackingFailed(Exception ex, string operation, int userId);
}
