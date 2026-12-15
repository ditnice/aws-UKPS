using Amazon.Runtime;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;

namespace UKPS.Api.Application.Authentication;

internal sealed partial class PasswordChangeTracker(
    AppDbContext appDbContext,
    IDateTimeProvider dateTimeProvider,
    ILogger<PasswordChangeTracker> logger
)
{
    private readonly ILogger<PasswordChangeTracker> _logger = logger;

    /// <summary>
    /// Runs a Cognito password change with a pending change recorded first. On success the caller
    /// must record the change with the returned id. If the outcome is unknown, the pending change
    /// is kept, so the user does not count as signed in with the current password.
    /// </summary>
    internal async Task<(Result<TError> Result, Guid ChangeId)> Track<TError>(
        int userId,
        Func<Task<Result<TError>>> changePassword,
        CancellationToken cancellationToken
    )
        where TError : notnull
    {
        Guid changeId = await appDbContext.BeginPasswordChange(
            userId,
            dateTimeProvider.GetUtcNow(),
            cancellationToken
        );

        Result<TError> result;
        try
        {
            result = await changePassword();
        }
        catch (AmazonServiceException ex) when ((int)ex.StatusCode is >= 400 and < 500)
        {
            await Discard(changeId, userId);
            throw;
        }

        if (result.IsErr)
        {
            await Discard(changeId, userId);
        }

        return (result, changeId);
    }

    // A change left pending only understates the sign-in state, so it must not hide the result.
#pragma warning disable CA1031
    private async Task Discard(Guid changeId, int userId)
    {
        try
        {
            await appDbContext.DiscardPasswordChange(changeId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogPendingChangeNotDiscarded(ex, userId);
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Failed to discard the rejected password change for user {UserId}."
    )]
    private partial void LogPendingChangeNotDiscarded(Exception exception, int userId);
}
