using Shouldly;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Enums;
using static UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationAction;

namespace UKPS.Api.Tests.Application.InternalServices.Authorisation;

public class RegistrationReviewPolicyTests
{
    private const OrganisationRegistrationType Medicines =
        OrganisationRegistrationType.TreatmentMedicines;
    private const OrganisationRegistrationType Vaccines =
        OrganisationRegistrationType.PreventativeVaccines;
    private const OrganisationRegistrationType Both =
        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines;
    private const OrganisationRegistrationType HorizonScanning =
        OrganisationRegistrationType.HorizonScanning;
    private const OrganisationRegistrationType Strategic =
        OrganisationRegistrationType.StrategicReporting;

    private const UserOrgStatus Requested = UserOrgStatus.RequestedAccess;
    private const UserOrgStatus Rejected = UserOrgStatus.Rejected;
    private const UserOrgStatus PendingSignature = UserOrgStatus.ApprovedPendingSignature;
    private const UserOrgStatus AwaitingSetup = UserOrgStatus.AwaitingSetup;
    private const UserOrgStatus Active = UserOrgStatus.Active;
    private const UserOrgStatus Removed = UserOrgStatus.Removed;

    private static readonly OrganisationRegistrationAction[] _manage =
    [
        Approve,
        Reject,
        ChangeScope,
    ];

    private static readonly UserOrgStatus[] _organisationStatuses =
    [
        Requested,
        Rejected,
        PendingSignature,
        AwaitingSetup,
        Active,
        Removed,
    ];

    private static readonly HashSet<(ApprovalBody, OrganisationRegistrationType)> _visible =
    [
        (ApprovalBody.Abpi, Medicines),
        (ApprovalBody.Abpi, Both),
        (ApprovalBody.Jcvi, Vaccines),
        (ApprovalBody.Jcvi, Both),
        (ApprovalBody.Nice, Medicines),
        (ApprovalBody.Nice, Vaccines),
        (ApprovalBody.Nice, Both),
        (ApprovalBody.Nice, HorizonScanning),
        (ApprovalBody.Nice, Strategic),
    ];

    // Every combination not listed here permits nothing, in enum order.
    private static readonly Dictionary<
        (ApprovalBody, OrganisationRegistrationType, UserOrgStatus),
        OrganisationRegistrationAction[]
    > _permitted = new()
    {
        [(ApprovalBody.Abpi, Medicines, Requested)] = _manage,
        [(ApprovalBody.Abpi, Both, Requested)] = _manage,
        [(ApprovalBody.Jcvi, Vaccines, Requested)] = _manage,
        [(ApprovalBody.Nice, HorizonScanning, Requested)] = _manage,
        [(ApprovalBody.Nice, Strategic, Requested)] = _manage,
        [(ApprovalBody.Nice, Medicines, Rejected)] = [ChangeScope, OverturnRejection],
        [(ApprovalBody.Nice, Vaccines, Rejected)] = [ChangeScope, OverturnRejection],
        [(ApprovalBody.Nice, Both, Rejected)] = [ChangeScope, OverturnRejection],
        [(ApprovalBody.Nice, HorizonScanning, Rejected)] = [ChangeScope, OverturnRejection],
        [(ApprovalBody.Nice, Strategic, Rejected)] = [ChangeScope, OverturnRejection],
        [(ApprovalBody.Nice, Medicines, Active)] = [ChangeScope, RevokeAccess],
        [(ApprovalBody.Nice, Vaccines, Active)] = [ChangeScope, RevokeAccess],
        [(ApprovalBody.Nice, Both, Active)] = [RevokeAccess],
        [(ApprovalBody.Nice, HorizonScanning, Active)] = [RevokeAccess],
        [(ApprovalBody.Nice, Strategic, Active)] = [ChangeScope, RevokeAccess],
        [(ApprovalBody.Nice, Medicines, Removed)] = [RestoreAccess],
        [(ApprovalBody.Nice, Vaccines, Removed)] = [RestoreAccess],
        [(ApprovalBody.Nice, Both, Removed)] = [RestoreAccess],
        [(ApprovalBody.Nice, HorizonScanning, Removed)] = [RestoreAccess],
        [(ApprovalBody.Nice, Strategic, Removed)] = [RestoreAccess],
    };

    public static TheoryData<
        ApprovalBody?,
        OrganisationRegistrationType,
        UserOrgStatus
    > AllCombinations()
    {
        TheoryData<ApprovalBody?, OrganisationRegistrationType, UserOrgStatus> data = [];
        ApprovalBody?[] bodies = [null, .. Enum.GetValues<ApprovalBody>().Cast<ApprovalBody?>()];
        foreach (ApprovalBody? body in bodies)
        {
            foreach (
                OrganisationRegistrationType type in Enum.GetValues<OrganisationRegistrationType>()
            )
            {
                foreach (UserOrgStatus status in _organisationStatuses)
                {
                    data.Add(body, type, status);
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void GetPermittedActions_MatchesTheApprovalMatrix(
        ApprovalBody? body,
        OrganisationRegistrationType type,
        UserOrgStatus status
    )
    {
        OrganisationRegistrationAction[] expected =
            body is { } b && _permitted.TryGetValue((b, type, status), out var actions)
                ? actions
                : [];

        RegistrationReviewPolicy
            .CanView(body, type, null)
            .ShouldBe(body is { } visibleTo && _visible.Contains((visibleTo, type)));
        RegistrationReviewPolicy.GetPermittedActions(body, type, status, null).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserOrgStatus.Inactive)]
    [InlineData(UserOrgStatus.Deactivated)]
    public void GetPermittedActions_MembershipOnlyStatus_Throws(UserOrgStatus status)
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            RegistrationReviewPolicy.GetPermittedActions(ApprovalBody.Nice, Medicines, status, null)
        );
    }

    [Theory]
    [InlineData(Medicines, ApprovalBody.Abpi)]
    [InlineData(Vaccines, ApprovalBody.Jcvi)]
    [InlineData(Both, ApprovalBody.Abpi)]
    [InlineData(HorizonScanning, ApprovalBody.Nice)]
    [InlineData(Strategic, ApprovalBody.Nice)]
    public void GetManagingBody_ReturnsTheBodyForTheScope(
        OrganisationRegistrationType type,
        ApprovalBody expected
    )
    {
        RegistrationReviewPolicy.GetManagingBody(type).ShouldBe(expected);
    }

    [Theory]
    [InlineData(ApprovalBody.Abpi, new[] { Medicines, Both })]
    [InlineData(ApprovalBody.Jcvi, new[] { Vaccines, Both })]
    [InlineData(ApprovalBody.Nice, new[] { Medicines, Vaccines, Both, HorizonScanning, Strategic })]
    public void GetVisibleTypes_ReturnsTheScopesTheBodySees(
        ApprovalBody body,
        OrganisationRegistrationType[] expected
    )
    {
        RegistrationReviewPolicy.GetVisibleTypes(body).ShouldBe(expected, ignoreOrder: true);
    }

    [Theory]
    [InlineData(ApprovalBody.Jcvi, Vaccines, true)]
    [InlineData(ApprovalBody.Jcvi, Medicines, false)]
    [InlineData(ApprovalBody.Abpi, Both, true)]
    [InlineData(ApprovalBody.Abpi, Strategic, false)]
    [InlineData(ApprovalBody.Nice, Vaccines, true)]
    [InlineData(null, Medicines, false)]
    public void CanView_DependsOnTheBodyAndScopeOnly(
        ApprovalBody? body,
        OrganisationRegistrationType type,
        bool expected
    )
    {
        RegistrationReviewPolicy.CanView(body, type, null).ShouldBe(expected);
    }

    [Theory]
    [InlineData(ApprovalBody.Jcvi, Vaccines, Requested, Both)]
    [InlineData(ApprovalBody.Jcvi, Vaccines, Requested, HorizonScanning)]
    [InlineData(ApprovalBody.Abpi, Both, Requested, Strategic)]
    [InlineData(ApprovalBody.Nice, HorizonScanning, Requested, Vaccines)]
    [InlineData(ApprovalBody.Nice, Vaccines, Rejected, Medicines)]
    [InlineData(ApprovalBody.Nice, Both, Rejected, HorizonScanning)]
    [InlineData(ApprovalBody.Nice, HorizonScanning, Rejected, Strategic)]
    [InlineData(ApprovalBody.Nice, Medicines, Active, Both)]
    [InlineData(ApprovalBody.Nice, Vaccines, Active, Both)]
    [InlineData(ApprovalBody.Nice, Strategic, Active, HorizonScanning)]
    public void CanChangeScope_PermittedChange_IsAllowed(
        ApprovalBody body,
        OrganisationRegistrationType from,
        UserOrgStatus status,
        OrganisationRegistrationType to
    )
    {
        RegistrationReviewPolicy.CanChangeScope(body, from, status, to, null).ShouldBeTrue();
    }

    [Theory]
    [InlineData(ApprovalBody.Jcvi, Vaccines, Requested, Vaccines)]
    [InlineData(ApprovalBody.Jcvi, Both, Requested, Vaccines)]
    [InlineData(ApprovalBody.Nice, Medicines, Requested, Both)]
    [InlineData(ApprovalBody.Abpi, Medicines, Rejected, Both)]
    [InlineData(ApprovalBody.Jcvi, Vaccines, Rejected, Both)]
    [InlineData(ApprovalBody.Nice, Medicines, PendingSignature, Both)]
    [InlineData(ApprovalBody.Nice, Medicines, AwaitingSetup, Both)]
    [InlineData(ApprovalBody.Nice, Medicines, Active, Vaccines)]
    [InlineData(ApprovalBody.Nice, Medicines, Active, HorizonScanning)]
    [InlineData(ApprovalBody.Nice, Both, Active, Medicines)]
    [InlineData(ApprovalBody.Nice, HorizonScanning, Active, Strategic)]
    [InlineData(ApprovalBody.Nice, Strategic, Active, Medicines)]
    [InlineData(ApprovalBody.Nice, Medicines, Removed, Both)]
    [InlineData(ApprovalBody.Abpi, Medicines, Active, Both)]
    public void CanChangeScope_OtherChange_IsRefused(
        ApprovalBody body,
        OrganisationRegistrationType from,
        UserOrgStatus status,
        OrganisationRegistrationType to
    )
    {
        RegistrationReviewPolicy.CanChangeScope(body, from, status, to, null).ShouldBeFalse();
    }

    [Fact]
    public void CanChangeScope_WithoutApprovalBody_IsRefused()
    {
        RegistrationReviewPolicy
            .CanChangeScope(null, Medicines, Requested, Both, null)
            .ShouldBeFalse();
    }

    // NICE, JCVI and ABPI as seeded, each looked at by every body, in every status.
    public static TheoryData<
        ApprovalBody,
        ApprovalBody,
        OrganisationRegistrationType,
        UserOrgStatus
    > ApprovalBodyOrganisations()
    {
        (ApprovalBody, OrganisationRegistrationType)[] organisations =
        [
            (ApprovalBody.Nice, HorizonScanning),
            (ApprovalBody.Jcvi, HorizonScanning),
            (ApprovalBody.Abpi, Strategic),
        ];
        TheoryData<ApprovalBody, ApprovalBody, OrganisationRegistrationType, UserOrgStatus> data =
        [];
        foreach (ApprovalBody body in Enum.GetValues<ApprovalBody>())
        {
            foreach (
                (ApprovalBody organisationBody, OrganisationRegistrationType type) in organisations
            )
            {
                foreach (UserOrgStatus status in _organisationStatuses)
                {
                    data.Add(body, organisationBody, type, status);
                }
            }
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(ApprovalBodyOrganisations))]
    public void ApprovalBodyOrganisation_CannotBeViewedOrActedOn(
        ApprovalBody body,
        ApprovalBody organisationBody,
        OrganisationRegistrationType type,
        UserOrgStatus status
    )
    {
        RegistrationReviewPolicy.CanView(body, type, organisationBody).ShouldBeFalse();
        RegistrationReviewPolicy
            .GetPermittedActions(body, type, status, organisationBody)
            .ShouldBeEmpty();
        foreach (OrganisationRegistrationType to in Enum.GetValues<OrganisationRegistrationType>())
        {
            RegistrationReviewPolicy
                .CanChangeScope(body, type, status, to, organisationBody)
                .ShouldBeFalse();
        }
    }
}
