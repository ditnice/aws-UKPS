using Shouldly;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using static UKPS.Api.Persistence.Entities.Identity.OrganisationStateMachine;

namespace UKPS.Api.Tests.Persistence.Entities.Identity;

public sealed class OrganisationStateMachineTests
{
    // Every status and command not listed here is refused.
    private static readonly Dictionary<(UserOrgStatus, Command), UserOrgStatus> _transitions = new()
    {
        [(UserOrgStatus.RequestedAccess, Command.Approve)] = UserOrgStatus.ApprovedPendingSignature,
        [(UserOrgStatus.RequestedAccess, Command.Reject)] = UserOrgStatus.Rejected,
        [(UserOrgStatus.RequestedAccess, Command.ChangeScope)] = UserOrgStatus.RequestedAccess,
        [(UserOrgStatus.RequestedAccess, Command.Supersede)] = UserOrgStatus.Rejected,
        [(UserOrgStatus.Rejected, Command.OverturnRejection)] =
            UserOrgStatus.ApprovedPendingSignature,
        [(UserOrgStatus.Rejected, Command.ChangeScope)] = UserOrgStatus.ApprovedPendingSignature,
        [(UserOrgStatus.Rejected, Command.Supersede)] = UserOrgStatus.Rejected,
        [(UserOrgStatus.Active, Command.ChangeScope)] = UserOrgStatus.Active,
    };

    [Fact]
    public void TrySendCommand_MatchesTheOrganisationLifecycle()
    {
        foreach (UserOrgStatus status in Enum.GetValues<UserOrgStatus>())
        {
            foreach (Command command in Enum.GetValues<Command>())
            {
                var stateMachine = new OrganisationStateMachine(status);

                var result = stateMachine.TrySendCommand(command);

                UserOrgStatus expected = _transitions.TryGetValue(
                    (status, command),
                    out UserOrgStatus next
                )
                    ? next
                    : status;
                result.Success.ShouldBe(
                    _transitions.ContainsKey((status, command)),
                    $"{command} from {status}"
                );
                result.CurrentState.ShouldBe(expected, $"{command} from {status}");
            }
        }
    }
}
