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

    public Task TrackPasswordChecked(
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    ) =>
        ExecuteWithRetry(
            async (context, ct) =>
            {
                bool hasCompletedAttempt = await context.PasswordSignInAttempts.AnyAsync(
                    x =>
                        x.UserId == userId
                        && x.PasswordCheckPassedAt != null
                        && x.MfaCompletedAt != null,
                    ct
                );
                if (hasCompletedAttempt)
                {
                    return;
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

                attempt.MarkPasswordChecked(authenticationSession, _dateTimeProvider.GetUtcNow());
                await context.SaveChangesAsync(ct);
            },
            cancellationToken
        );

    // False when no password check passed in this session.
    public Task<bool> TrackMfaCompleted(
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    ) =>
        ExecuteWithRetry(
            async (context, ct) =>
            {
                PasswordSignInAttempt? attempt = await FindAttempt(
                    context,
                    userId,
                    authenticationSession,
                    ct
                );
                if (
                    attempt is null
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
            },
            cancellationToken
        );

    // Runs after the password has changed, so failure must not stop the sign-out that follows.
#pragma warning disable CA1031
    public async Task TrackPasswordChanged(int userId)
    {
        try
        {
            await DeleteAttempts(userId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogPasswordChangedTrackingFailed(ex, userId);
        }
    }
#pragma warning restore CA1031

    private Task DeleteAttempts(int userId, CancellationToken cancellationToken) =>
        ExecuteWithRetry(
            async (context, ct) =>
            {
                await context
                    .PasswordSignInAttempts.Where(x => x.UserId == userId)
                    .ExecuteDeleteAsync(ct);
            },
            cancellationToken
        );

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

    private async Task ExecuteWithRetry(
        Func<AppDbContext, CancellationToken, Task> operation,
        CancellationToken cancellationToken
    ) =>
        await ExecuteWithRetry<object?>(
            async (context, ct) =>
            {
                await operation(context, ct);
                return null;
            },
            cancellationToken
        );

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
        Message = "Failed to delete password sign-in attempts after password change for user {UserId}."
    )]
    private partial void LogPasswordChangedTrackingFailed(Exception ex, int userId);
}
