using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Persistence.StateMachines;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class UserOrgMembership
{
    public int Id { get; set; }
    public required UserRole UserRole { get; set; }
    public required UserOrgMembershipStatus Status
    {
        get => _statusManager.State;
        init => _statusManager = new UserOrgMembershipStateMachine(value);
    }
    public required PharmaceuticalEntity AllowedPharmaceuticalEntity { get; set; }
    public required DateTime CreatedAt { get; set; }

    public int UserId { get; set; }
    public User? User { get; set; }
    public int OrganisationId { get; set; }
    public Organisation? Organisation { get; set; }
    public bool IsSelectedAsCurrentOrganisation { get; set; }

    /// <summary>
    /// The statuses of a membership that is enabled. Inactive only records a lack of recent
    /// activity, so an inactive membership is still enabled.
    /// </summary>
    internal static IReadOnlyCollection<UserOrgMembershipStatus> EnabledStatuses { get; } =
    [UserOrgMembershipStatus.Active, UserOrgMembershipStatus.Inactive];

    private UserOrgMembershipStateMachine _statusManager = new UserOrgMembershipStateMachine(
        UserOrgMembershipStatus.AwaitingSetup
    );

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryFinaliseSetup() =>
        _statusManager.TrySendCommand(UserOrgMembershipStateMachine.Command.FinaliseSetup);

    internal void FinaliseSetup() =>
        _statusManager.SendCommand(UserOrgMembershipStateMachine.Command.FinaliseSetup);

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryDeactivate() =>
        _statusManager.TrySendCommand(UserOrgMembershipStateMachine.Command.Deactivate);

    internal void Deactivate() =>
        _statusManager.SendCommand(UserOrgMembershipStateMachine.Command.Deactivate);

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryReactivate() =>
        _statusManager.TrySendCommand(UserOrgMembershipStateMachine.Command.Reactivate);

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryRemove() =>
        _statusManager.TrySendCommand(UserOrgMembershipStateMachine.Command.Remove);

    internal bool IsAuthorised() => EnabledStatuses.Contains(Status);

    /// <summary>
    /// Records activity on the membership: an inactive membership becomes active again. Any
    /// other status is left unchanged.
    /// </summary>
    internal void RecordActivity()
    {
        if (Status == UserOrgMembershipStatus.Inactive)
        {
            _statusManager.SendCommand(UserOrgMembershipStateMachine.Command.MarkedAsActive);
        }
    }

    /// <summary>
    /// Whether the user can select the organisation as their current organisation: the membership
    /// must be authorised or deactivated and the organisation itself must be active. Deactivated
    /// memberships are selectable so the user can reach the deactivated page for that organisation.
    /// </summary>
    internal bool IsSelectable() =>
        (IsAuthorised() || Status == UserOrgMembershipStatus.Deactivated) && IsOrganisationActive();

    internal bool IsOrganisationActive()
    {
        if (Organisation is null)
        {
            throw new InvalidOperationException(
                "Cannot check the organisation status because the membership's organisation has not been loaded."
            );
        }

        return Organisation.Status == UserOrgStatus.Active;
    }

    public static IEnumerable<UserMembershipAction> GetPermittedActions(
        UserOrgMembershipStatus status
    )
    {
        UserMembershipAction[] nonCommandRelatedActions =
            status == UserOrgMembershipStatus.Active || status == UserOrgMembershipStatus.Inactive
                ? [UserMembershipAction.EditUserRole, UserMembershipAction.ManageUserDetails]
                : [];
        var statusManager = new UserOrgMembershipStateMachine(status);
        IEnumerable<UserOrgMembershipStateMachine.Command> permittedCommands =
            statusManager.GetPermittedStateChangingCommands();
        return GetActionsFromPermittedCommands(permittedCommands).Concat(nonCommandRelatedActions);
    }

    private static IEnumerable<UserMembershipAction> GetActionsFromPermittedCommands(
        IEnumerable<UserOrgMembershipStateMachine.Command> permittedCommands
    )
    {
        return permittedCommands.Select(ConvertCommandToAction).OfType<UserMembershipAction>();
    }

    private static UserMembershipAction? ConvertCommandToAction(
        UserOrgMembershipStateMachine.Command x
    )
    {
        return x switch
        {
            UserOrgMembershipStateMachine.Command.AccessGranted =>
                UserMembershipAction.ApproveMembership,
            UserOrgMembershipStateMachine.Command.RequestRejected =>
                UserMembershipAction.RejectMembership,
            UserOrgMembershipStateMachine.Command.Deactivate =>
                UserMembershipAction.DeactivateMembership,
            UserOrgMembershipStateMachine.Command.Reactivate =>
                UserMembershipAction.ReactivateMembership,
            UserOrgMembershipStateMachine.Command.Remove => UserMembershipAction.RemoveUser,
            _ => null,
        };
    }
}
