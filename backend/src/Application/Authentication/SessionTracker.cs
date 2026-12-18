using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Authentication;

// Own context so unrelated pending changes on the request's context are never saved with it.
internal sealed class SessionTracker
{
    private readonly IDbContextFactory<AppDbContext> _dbContextFactory;
    private readonly IDateTimeProvider _dateTimeProvider;

    public SessionTracker(
        IDbContextFactory<AppDbContext> dbContextFactory,
        IDateTimeProvider dateTimeProvider
    )
    {
        _dbContextFactory = dbContextFactory;
        _dateTimeProvider = dateTimeProvider;
    }

    public async Task TrackPasswordChecked(
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    )
    {
        await using AppDbContext context = await _dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
            x => x.UserId == userId,
            cancellationToken
        );
        if (session is null)
        {
            session = new UserSession { UserId = userId };
            context.UserSessions.Add(session);
        }

        session.MarkPasswordChecked(authenticationSession, _dateTimeProvider.GetUtcNow());
        await context.SaveChangesAsync(cancellationToken);
    }

    // False when the session doesn't match the one whose password check passed.
    public async Task<bool> TrackMfaCompleted(
        int userId,
        string authenticationSession,
        CancellationToken cancellationToken
    )
    {
        await using AppDbContext context = await _dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
            x => x.UserId == userId,
            cancellationToken
        );
        if (
            session is null
            || !session.MarkMfaCompleted(authenticationSession, _dateTimeProvider.GetUtcNow())
        )
        {
            return false;
        }

        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task TrackPasswordChanged(int userId, CancellationToken cancellationToken) =>
        Reset(userId, cancellationToken);

    private async Task Reset(int userId, CancellationToken cancellationToken)
    {
        await using AppDbContext context = await _dbContextFactory.CreateDbContextAsync(
            cancellationToken
        );
        UserSession? session = await context.UserSessions.FirstOrDefaultAsync(
            x => x.UserId == userId,
            cancellationToken
        );
        if (session is null)
        {
            return;
        }

        session.Reset();
        await context.SaveChangesAsync(cancellationToken);
    }
}
