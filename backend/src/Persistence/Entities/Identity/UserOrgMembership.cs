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

    internal void FinaliseSetup(int updatedBy, DateTime now) =>
        SendAuditedCommand(UserOrgMembershipStateMachine.Command.FinaliseSetup, updatedBy, now);

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryDeactivate(
        int updatedBy,
        DateTime now
    ) =>
        TrySendAuditedCommand(
            UserOrgMembershipStateMachine.Command.Deactivate,
            IamEventType.Disabled,
            updatedBy,
            now
        );

    internal void Deactivate() =>
        _statusManager.SendCommand(UserOrgMembershipStateMachine.Command.Deactivate);

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryReactivate(
        int updatedBy,
        DateTime now
    ) =>
        TrySendAuditedCommand(
            UserOrgMembershipStateMachine.Command.Reactivate,
            IamEventType.Enabled,
            updatedBy,
            now
        );

    internal void ChangeRole(UserRole userRole, int updatedBy, DateTime now)
    {
        if (UserRole == userRole)
        {
            return;
        }

        AddAudit(
            IamEventType.RoleChanged,
            UserAuditFieldPaths.MembershipUserRole,
            UserRole.ToString(),
            userRole.ToString(),
            updatedBy,
            now
        );
        UserRole = userRole;
    }

    internal StateMachineTransitionResult<UserOrgMembershipStatus> TryRemove() =>
        _statusManager.TrySendCommand(UserOrgMembershipStateMachine.Command.Remove);

    internal bool IsAuthorised() => EnabledStatuses.Contains(Status);

    /// <summary>
    /// Records activity on the membership: an inactive membership becomes active again. Any
    /// other status is left unchanged.
    /// </summary>
    internal void RecordActivity(int updatedBy, DateTime now)
    {
        if (Status == UserOrgMembershipStatus.Inactive)
        {
            SendAuditedCommand(
                UserOrgMembershipStateMachine.Command.MarkedAsActive,
                updatedBy,
                now
            );
        }
    }

    private void SendAuditedCommand(
        UserOrgMembershipStateMachine.Command command,
        int updatedBy,
        DateTime now
    )
    {
        UserOrgMembershipStatus previousStatus = Status;
        _statusManager.SendCommand(command);
        AddStatusAudit(IamEventType.StatusChanged, previousStatus, updatedBy, now);
    }

    private StateMachineTransitionResult<UserOrgMembershipStatus> TrySendAuditedCommand(
        UserOrgMembershipStateMachine.Command command,
        IamEventType eventType,
        int updatedBy,
        DateTime now
    )
    {
        UserOrgMembershipStatus previousStatus = Status;
        StateMachineTransitionResult<UserOrgMembershipStatus> result =
            _statusManager.TrySendCommand(command);
        if (result.HasChanged)
        {
            AddStatusAudit(eventType, previousStatus, updatedBy, now);
        }

        return result;
    }

    private void AddStatusAudit(
        IamEventType eventType,
        UserOrgMembershipStatus previousStatus,
        int updatedBy,
        DateTime now
    ) =>
        AddAudit(
            eventType,
            UserAuditFieldPaths.MembershipStatus,
            previousStatus.ToString(),
            Status.ToString(),
            updatedBy,
            now
        );

    // Membership changes are recorded on the user's audit history, with this organisation.
    private void AddAudit(
        IamEventType eventType,
        string fieldPath,
        string oldValue,
        string newValue,
        int updatedBy,
        DateTime now
    )
    {
        User user =
            User
            ?? throw new InvalidOperationException(
                "Cannot audit the membership change because the membership's user has not been loaded."
            );
        user.UserAudits.Add(
            UserAudit.ForMembership(
                OrganisationId,
                eventType,
                fieldPath,
                oldValue,
                newValue,
                updatedBy,
                now
            )
        );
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
        UserMembershipAction[] nonCommandRelatedActions = status switch
        {
            UserOrgMembershipStatus.Active or UserOrgMembershipStatus.Inactive =>
            [
                UserMembershipAction.EditUserRole,
                UserMembershipAction.ManageUserDetails,
            ],
            UserOrgMembershipStatus.AwaitingSetup => [UserMembershipAction.ResendInvitation],
            _ => [],
        };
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
