using UKPS.Api.Persistence.Enums;
using UKPS.Api.Persistence.StateMachines;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// The organisation status changes an approval body's decisions make
/// (documentation/iam/approval-bodies.md#organisation-statuses).
/// </summary>
internal sealed class OrganisationStateMachine
    : StateMachine<UserOrgStatus, OrganisationStateMachine.Command>
{
    public OrganisationStateMachine(UserOrgStatus initialState)
        : base(initialState)
    {
        ForState(
            UserOrgStatus.RequestedAccess,
            x =>
            {
                x.On(Command.Approve, UserOrgStatus.ApprovedPendingSignature);
                x.On(Command.Reject, UserOrgStatus.Rejected);
                x.On(Command.ChangeScope, UserOrgStatus.RequestedAccess);
                x.On(Command.Supersede, UserOrgStatus.Rejected);
            }
        );

        // Changing a rejected organisation's scope approves it.
        ForState(
            UserOrgStatus.Rejected,
            x =>
            {
                x.On(Command.OverturnRejection, UserOrgStatus.ApprovedPendingSignature);
                x.On(Command.ChangeScope, UserOrgStatus.ApprovedPendingSignature);
                x.On(Command.Supersede, UserOrgStatus.Rejected);
            }
        );

        ForState(UserOrgStatus.Active, x => x.On(Command.ChangeScope, UserOrgStatus.Active));
    }

    internal enum Command
    {
        Approve = 0,
        Reject = 1,
        OverturnRejection = 2,
        ChangeScope = 3,
        Supersede = 4,
    }
}
