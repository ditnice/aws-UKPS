using Microsoft.EntityFrameworkCore;
using Npgsql;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Authentication;

// Own context so unrelated pending changes on the request's context are never saved with it.
internal sealed partial class SessionTracker
{
    private const int MaxRetryCount = 3;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(3);

    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ILogger<SessionTracker> _logger;

    public SessionTracker(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDateTimeProvider dateTimeProvider,
        ILogger<SessionTracker> logger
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
                UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
                    x => x.UserId == userId,
                    ct
                );
                if (session is null)
                {
                    session = new UserSession { UserId = userId };
                    context.UserSessions.Add(session);
                }

                session.MarkPasswordChecked(authenticationSession, _dateTimeProvider.GetUtcNow());
                await context.SaveChangesAsync(ct);
            },
            cancellationToken
        );

    // False when the session doesn't match the one whose password check passed.
    public Task<bool> TrackMfaCompleted(
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    ) =>
        ExecuteWithRetry(
            async (context, ct) =>
            {
                UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
                    x => x.UserId == userId,
                    ct
                );
                if (
                    session is null
                    || !session.MarkMfaCompleted(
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
            await Reset(userId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogPasswordChangedTrackingFailed(ex, userId);
        }
    }
#pragma warning restore CA1031

    private Task Reset(int userId, CancellationToken cancellationToken) =>
        ExecuteWithRetry(
            async (context, ct) =>
            {
                UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
                    x => x.UserId == userId,
                    ct
                );
                if (session is null)
                {
                    return;
                }

                session.Reset();
                await context.SaveChangesAsync(ct);
            },
            cancellationToken
        );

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
    // concurrent writes to the same user's row: a duplicate insert or an xmin conflict reruns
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
                SessionTracker.MaxRetryCount,
                SessionTracker.MaxRetryDelay,
                [PostgresErrorCodes.UniqueViolation]
            ) { }

        protected override bool ShouldRetryOn(Exception? exception) =>
            exception is DbUpdateConcurrencyException || base.ShouldRetryOn(exception);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to reset session after password change for user {UserId}."
    )]
    private partial void LogPasswordChangedTrackingFailed(Exception ex, int userId);
}
