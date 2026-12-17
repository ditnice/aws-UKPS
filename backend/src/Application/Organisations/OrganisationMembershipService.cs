using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using DeactivateUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationMembershipDto,
    UKPS.Api.Application.Organisations.Errors.OrganisationMembershipDeactivateUserError
>;
using ReactivateUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationMembershipDto,
    UKPS.Api.Application.Organisations.Errors.OrganisationMembershipReactivateUserError
>;
using UpdateUserRoleResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationMembershipDto,
    UKPS.Api.Application.Organisations.Errors.OrganisationMembershipUpdateUserRoleError
>;

namespace UKPS.Api.Application.Organisations;

internal sealed class OrganisationMembershipService(
    AppDbContext dbContext,
    IOrganisationAuthoriser organisationAuthoriser,
    ICurrentUserInfoService currentUserInfoService,
    CurrentDbUserEntityService currentDbUserEntityService,
    IDateTimeProvider dateTimeProvider,
    IEmailService emailService
) : IOrganisationMembershipService
{
    public async Task<UpdateUserRoleResult> UpdateUserRole(
        int organisationId,
        int membershipId,
        UpdateOrgMembershipUserRoleCommandDto command,
        CancellationToken cancellationToken
    )
    {
        currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        if (
            !organisationAuthoriser.CanPerformOperationOnOrganisation(
                Operation.Update,
                organisationId
            )
        )
        {
            var error = new OrganisationMembershipUpdateUserRoleError.NotAllowed(organisationId);
            return UpdateUserRoleResult.Err(error);
        }
        var membership = await dbContext
            .UserOrgMemberships.Include(x => x.User)
            .FirstOrDefaultAsync(
                x => x.OrganisationId == organisationId && x.Id == membershipId,
                cancellationToken
            );
        if (membership is null)
        {
            var error = new OrganisationMembershipUpdateUserRoleError.NotFound(
                organisationId,
                membershipId
            );
            return UpdateUserRoleResult.Err(error);
        }
        if (IsCurrentUsersOwnMembership(membership))
        {
            return UpdateUserRoleResult.Err(
                new OrganisationMembershipUpdateUserRoleError.CannotChangeOwnRole(membershipId)
            );
        }
        if (NonSuperUserTryingToManageSuperUser(membership, command))
        {
            return UpdateUserRoleResult.Err(
                new OrganisationMembershipUpdateUserRoleError.CannotManageSuperRole(membershipId)
            );
        }
        if (
            command.UserRole != UserRole.Champion
            && await WouldRemoveLastChampion(membership, cancellationToken)
        )
        {
            return UpdateUserRoleResult.Err(
                new OrganisationMembershipUpdateUserRoleError.LastRemainingChampion(membershipId)
            );
        }

        membership.ChangeRole(
            command.UserRole,
            await GetCurrentUserId(cancellationToken),
            dateTimeProvider.GetUtcNow()
        );
        await dbContext.SaveChangesAsync(cancellationToken);
        return UpdateUserRoleResult.Ok(MapToDto(membership));
    }

    public async Task<DeactivateUserResult> DeactivateMembership(
        int organisationId,
        int membershipId,
        CancellationToken cancellationToken
    )
    {
        currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        if (
            !organisationAuthoriser.CanPerformOperationOnOrganisation(
                Operation.Update,
                organisationId
            )
        )
        {
            var error = new OrganisationMembershipDeactivateUserError.NotAllowed(organisationId);
            return DeactivateUserResult.Err(error);
        }
        var membership = await dbContext.UserOrgMemberships.GetByOrgAndMembershipId(
            organisationId,
            membershipId,
            cancellationToken
        );
        if (membership is null)
        {
            return DeactivateUserResult.Err(
                new OrganisationMembershipDeactivateUserError.NotFound()
            );
        }
        if (IsCurrentUsersOwnMembership(membership))
        {
            return DeactivateUserResult.Err(
                new OrganisationMembershipDeactivateUserError.CannotDeactivateSelf(membershipId)
            );
        }
        if (await WouldRemoveLastChampion(membership, cancellationToken))
        {
            return DeactivateUserResult.Err(
                new OrganisationMembershipDeactivateUserError.LastRemainingChampion(membershipId)
            );
        }

        var result = membership.TryDeactivate(
            await GetCurrentUserId(cancellationToken),
            dateTimeProvider.GetUtcNow()
        );
        if (!result.Success)
        {
            return DeactivateUserResult.Err(
                new OrganisationMembershipDeactivateUserError.NotAllowedInCurrentState(
                    result.ConvertToUserOrgStatusTransitionResult()
                )
            );
        }
        await dbContext.SaveChangesAsync(cancellationToken);

        if (result.HasChanged)
        {
            await SendDeactivationNotification(membership, cancellationToken);
        }

        return DeactivateUserResult.Ok(MapToDto(membership));
    }

    public async Task<ReactivateUserResult> ReactivateMembership(
        int organisationId,
        int membershipId,
        CancellationToken cancellationToken
    )
    {
        currentUserInfoService.ThrowIfOrganisationNotSelected(organisationId);

        if (
            !organisationAuthoriser.CanPerformOperationOnOrganisation(
                Operation.Update,
                organisationId
            )
        )
        {
            var error = new OrganisationMembershipReactivateUserError.NotAllowed();
            return ReactivateUserResult.Err(error);
        }
        var membership = await dbContext.UserOrgMemberships.GetByOrgAndMembershipId(
            organisationId,
            membershipId,
            cancellationToken
        );
        if (membership is null)
        {
            return ReactivateUserResult.Err(
                new OrganisationMembershipReactivateUserError.NotFound()
            );
        }
        var result = membership.TryReactivate(
            await GetCurrentUserId(cancellationToken),
            dateTimeProvider.GetUtcNow()
        );
        if (!result.Success)
        {
            return ReactivateUserResult.Err(
                new OrganisationMembershipReactivateUserError.NotAllowedInCurrentState(
                    result.ConvertToUserOrgStatusTransitionResult()
                )
            );
        }
        await dbContext.SaveChangesAsync(cancellationToken);

        if (result.HasChanged)
        {
            await emailService.SendEmail(
                new SendEmailCommand()
                {
                    PersonIdentifier = membership.User!.CognitoUsername,
                    RecipientAddress = membership.User.WorkEmail,
                    Email = new ReactivatedUserNotificationEmail()
                    {
                        OrganisationName = membership.Organisation!.OrganisationName,
                    },
                    RelatedEntity = new(
                        EmailRelatedEntityType.Organisation,
                        membership.OrganisationId
                    ),
                },
                cancellationToken
            );
        }
        return ReactivateUserResult.Ok(MapToDto(membership));
    }

    // Users must not be able to change their own role or deactivate themselves, regardless of
    // the permissions their role would otherwise grant them over the organisation.
    private bool IsCurrentUsersOwnMembership(UserOrgMembership membership) =>
        currentUserInfoService.IsCurrentUser(membership.User!);

    // Preserve an existing enabled champion; inactive champions are still contactable.
    private async Task<bool> WouldRemoveLastChampion(
        UserOrgMembership membership,
        CancellationToken cancellationToken
    ) =>
        membership.IsEnabledChampion()
        && !await dbContext.UserOrgMemberships.AnyOtherEnabledChampion(
            membership.OrganisationId,
            [membership.Id],
            cancellationToken
        );

    private Task SendDeactivationNotification(
        UserOrgMembership membership,
        CancellationToken cancellationToken
    ) =>
        emailService.SendEmail(
            new SendEmailCommand()
            {
                PersonIdentifier = membership.User!.CognitoUsername,
                RecipientAddress = membership.User.WorkEmail,
                Email = new DeactivatedUserNotificationEmail()
                {
                    OrganisationName = membership.Organisation!.OrganisationName,
                },
                RelatedEntity = new(EmailRelatedEntityType.Organisation, membership.OrganisationId),
            },
            cancellationToken
        );

    private bool NonSuperUserTryingToManageSuperUser(
        UserOrgMembership membership,
        UpdateOrgMembershipUserRoleCommandDto command
    )
    {
        CurrentUser currentUser = currentUserInfoService.GetCurrentUserInfo();
        return currentUser.UserRole != UserRole.Super
            && (membership.UserRole == UserRole.Super || command.UserRole == UserRole.Super);
    }

    private static OrganisationMembershipDto MapToDto(UserOrgMembership entity)
    {
        return new OrganisationMembershipDto
        {
            Id = entity.Id,
            UserId = entity.UserId,
            OrganisationId = entity.OrganisationId,
            UserRole = entity.UserRole,
            Status = entity.Status.ConvertToUserOrgStatus(),
            CreatedAt = entity.CreatedAt,
        };
    }

    private async Task<int> GetCurrentUserId(CancellationToken cancellationToken) =>
        (await currentDbUserEntityService.GetCurrentUser(cancellationToken)).Id;
}
