using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Users;

internal class AuthorisedUserActionsFinder
{
    private static readonly HashSet<UserMembershipAction> _actionsPermittedOnSelf =
    [
        UserMembershipAction.ManageUserDetails,
    ];

    private static readonly HashSet<UserMembershipAction> _superUserOnlyActions =
    [
        UserMembershipAction.RemoveUser,
        UserMembershipAction.ManageUserDetails,
    ];

    private readonly ICurrentUserInfoService _currentUserInfoService;

    public AuthorisedUserActionsFinder(ICurrentUserInfoService currentUserInfoService)
    {
        _currentUserInfoService = currentUserInfoService;
    }

    public record TargetUser
    {
        public required CognitoUsername? CognitoUsername { get; init; }
        public required bool HasRegistrationRequest { get; init; }
        public required UserOrgMembershipStatus? MembershipStatus { get; init; }
        public required UserRole? UserRole { get; init; }
    }

    public UserMembershipAction[] GetPermittedActions(TargetUser targetUser)
    {
        var currentUser = _currentUserInfoService.GetCurrentUserInfo();
        var allActions = targetUser.MembershipStatus is { } status
            ? UserOrgMembership.GetPermittedActions(status)
            : [];
        var availableActions = allActions.Where(a =>
            !(a == UserMembershipAction.EditUserRole && targetUser.UserRole == UserRole.Super)
        );

        var isSelf =
            targetUser.CognitoUsername is not null
            && currentUser.CognitoUsername == targetUser.CognitoUsername;
        if (isSelf)
        {
            return availableActions.Where(_actionsPermittedOnSelf.Contains).ToArray();
        }

        return currentUser.UserRole switch
        {
            not (UserRole.Champion or UserRole.Super) => [],
            _ when targetUser.HasRegistrationRequest =>
            [
                UserMembershipAction.ApproveMembership,
                UserMembershipAction.RejectMembership,
            ],
            UserRole.Super => availableActions.ToArray(),
            UserRole.Champion => availableActions
                .Where(a => !_superUserOnlyActions.Contains(a))
                .ToArray(),
        };
    }
}
