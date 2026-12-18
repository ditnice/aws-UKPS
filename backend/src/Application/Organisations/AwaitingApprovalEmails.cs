using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells every enabled member of an approval body that a registration request is theirs to review.
/// </summary>
internal static class AwaitingApprovalEmails
{
    public static async Task<List<SendEmailCommand>> For(
        AppDbContext dbContext,
        ApprovalBody body,
        int requestId,
        CancellationToken cancellationToken
    )
    {
        var members = await dbContext
            .UserOrgMemberships.Where(m =>
                m.Organisation!.ApprovalBody == body
                && UserOrgMembership.EnabledStatuses.Contains(m.Status)
            )
            .Select(m => new { m.User!.CognitoUsername, m.User.WorkEmail })
            .ToListAsync(cancellationToken);
        return
        [
            .. members.Select(member => new SendEmailCommand
            {
                PersonIdentifier = member.CognitoUsername,
                RecipientAddress = member.WorkEmail,
                Email = new OrganisationAwaitingApprovalEmail(),
                RelatedEntity = new(EmailRelatedEntityType.OrganisationRegistration, requestId),
            }),
        ];
    }
}
