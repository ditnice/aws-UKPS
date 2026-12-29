using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Authentication;

// Called after Cognito has, or may have, changed the user's MFA, so audit failure must not fail the request.
// Own context so unrelated pending changes on the request's context are never saved with it.
// CancellationToken.None: once Cognito is updated, a client cancel must not skip the audit.
internal sealed partial class MfaAuditWriter(
    IDbContextFactory<AppDbContext> dbContextFactory,
    IDateTimeProvider dateTimeProvider,
    ILogger<MfaAuditWriter> logger
)
{
    internal const string MfaResetIncompleteNote =
        "The reset did not complete. Some changes may have been made.";

#pragma warning disable CA1031
    public async Task TryAddMfaUpdatedAuditAsync(CognitoUsername cognitoUsername, MfaMethod method)
    {
        try
        {
            await using AppDbContext context = await dbContextFactory.CreateDbContextAsync(
                CancellationToken.None
            );
            int? userId = await context
                .Users.Where(u => u.CognitoUsername == cognitoUsername)
                .Select(u => (int?)u.Id)
                .FirstOrDefaultAsync(CancellationToken.None);

            if (userId is not { } id)
            {
                LogMfaAuditUserNotFound(method, cognitoUsername);
                return;
            }

            context.UserAudits.Add(
                new UserAudit()
                {
                    UserId = id,
                    EventType = IamEventType.MfaUpdated,
                    UpdatedBy = id,
                    UpdatedAt = dateTimeProvider.GetUtcNow(),
                    NewValue = method.ToString(),
                }
            );
            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogMfaAuditFailed(ex, method, cognitoUsername);
        }
    }

    public async Task TryAddMfaResetAuditAsync(int userId, int resetByUserId, bool completed)
    {
        try
        {
            await using AppDbContext context = await dbContextFactory.CreateDbContextAsync(
                CancellationToken.None
            );
            context.UserAudits.Add(
                new UserAudit()
                {
                    UserId = userId,
                    EventType = IamEventType.MfaReset,
                    UpdatedBy = resetByUserId,
                    UpdatedAt = dateTimeProvider.GetUtcNow(),
                    Notes = completed ? null : MfaResetIncompleteNote,
                }
            );
            await context.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            LogMfaResetAuditFailed(ex, userId, resetByUserId);
        }
    }
#pragma warning restore CA1031

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "No user found for Cognito user {CognitoUsername}; skipped {Method} MFA audit."
    )]
    private partial void LogMfaAuditUserNotFound(MfaMethod method, CognitoUsername cognitoUsername);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to save {Method} MFA audit for Cognito user {CognitoUsername}."
    )]
    private partial void LogMfaAuditFailed(
        Exception ex,
        MfaMethod method,
        CognitoUsername cognitoUsername
    );

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Failed to save MFA reset audit for user {UserId}, reset by user {ResetByUserId}."
    )]
    private partial void LogMfaResetAuditFailed(Exception ex, int userId, int resetByUserId);
}
