using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.InternalServices.Authorisation;

/// <summary>
/// Which approval body may view or act on an organisation that registered. An organisation's
/// scope is the registration type it is currently stored as, so changing the scope of a
/// requested registration moves it to the body that manages the new scope.
/// </summary>
// - Requested: the managing body approves, rejects or changes the scope to anything.
// - Rejected: NICE overturns, or changes the scope to anything, which approves it.
// - Approved pending signature, and signed awaiting setup: view only.
// - Active: NICE revokes access, or changes the scope to its one wider target.
// - Removed: NICE restores access.
// Only the latest request is acted on. Earlier ones are frozen: see CanView.
// Approval body organisations are never reviewed, by any body, themselves included.
internal static class RegistrationReviewPolicy
{
    private static readonly OrganisationRegistrationAction[] _manage =
    [
        OrganisationRegistrationAction.Approve,
        OrganisationRegistrationAction.Reject,
        OrganisationRegistrationAction.ChangeScope,
    ];

    private static readonly OrganisationRegistrationType[] _abpiTypes =
    [
        OrganisationRegistrationType.TreatmentMedicines,
        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
    ];

    private static readonly OrganisationRegistrationType[] _jcviTypes =
    [
        OrganisationRegistrationType.PreventativeVaccines,
        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
    ];

    private static readonly OrganisationRegistrationType[] _niceTypes =
        Enum.GetValues<OrganisationRegistrationType>();

    /// <summary>The body that approves or rejects a requested registration of this scope.</summary>
    public static ApprovalBody GetManagingBody(OrganisationRegistrationType type) =>
        type switch
        {
            OrganisationRegistrationType.TreatmentMedicines
            or OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines =>
                ApprovalBody.Abpi,
            OrganisationRegistrationType.PreventativeVaccines => ApprovalBody.Jcvi,
            OrganisationRegistrationType.HorizonScanning
            or OrganisationRegistrationType.StrategicReporting => ApprovalBody.Nice,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };

    /// <summary>The scopes a body can see, whatever the organisation's status.</summary>
    public static IReadOnlyCollection<OrganisationRegistrationType> GetVisibleTypes(
        ApprovalBody body
    ) =>
        body switch
        {
            ApprovalBody.Abpi => _abpiTypes,
            ApprovalBody.Jcvi => _jcviTypes,
            ApprovalBody.Nice => _niceTypes,
            _ => throw new ArgumentOutOfRangeException(nameof(body), body, null),
        };

    /// <summary>
    /// Whether a body can see something of this scope: an organisation by its current scope, or
    /// an earlier, frozen registration request by the scope it was decided under. Nothing can be
    /// done with a frozen request. <paramref name="organisationApprovalBody"/> is the
    /// organisation's own approval body, if it is one.
    /// </summary>
    public static bool CanView(
        ApprovalBody? body,
        OrganisationRegistrationType type,
        ApprovalBody? organisationApprovalBody
    ) =>
        body is { } actingBody
        && organisationApprovalBody is null
        && GetVisibleTypes(actingBody).Contains(type);

    /// <summary>
    /// What a body may do with an organisation, and its latest registration request, given the
    /// organisation's current scope and status, in <see cref="OrganisationRegistrationAction"/>
    /// order. Viewing is <see cref="CanView"/>. A user who isn't acting for an approval body may
    /// do nothing, and nobody may do anything with an approval body organisation.
    /// </summary>
    public static IReadOnlyCollection<OrganisationRegistrationAction> GetPermittedActions(
        ApprovalBody? body,
        OrganisationRegistrationType type,
        UserOrgStatus organisationStatus,
        ApprovalBody? organisationApprovalBody
    )
    {
        if (body is not { } actingBody || !CanView(actingBody, type, organisationApprovalBody))
        {
            return [];
        }

        bool isNice = actingBody == ApprovalBody.Nice;
        return organisationStatus switch
        {
            UserOrgStatus.RequestedAccess when GetManagingBody(type) == actingBody => _manage,
            UserOrgStatus.Rejected when isNice =>
            [
                OrganisationRegistrationAction.ChangeScope,
                OrganisationRegistrationAction.OverturnRejection,
            ],
            UserOrgStatus.Active when isNice => ActiveScopeChangeTarget(type) is null
                ? [OrganisationRegistrationAction.RevokeAccess]
                :
                [
                    OrganisationRegistrationAction.ChangeScope,
                    OrganisationRegistrationAction.RevokeAccess,
                ],
            UserOrgStatus.Removed when isNice => [OrganisationRegistrationAction.RestoreAccess],
            UserOrgStatus.RequestedAccess
            or UserOrgStatus.Rejected
            or UserOrgStatus.ApprovedPendingSignature
            or UserOrgStatus.AwaitingSetup
            or UserOrgStatus.Active
            or UserOrgStatus.Removed => [],
            _ => throw new ArgumentOutOfRangeException(
                nameof(organisationStatus),
                organisationStatus,
                "Organisations never have this status."
            ),
        };
    }

    /// <summary>
    /// Whether a body may change an organisation's scope to <paramref name="to"/>. A requested or
    /// rejected registration can move to any other scope. An active organisation can only move
    /// to its one wider scope.
    /// </summary>
    public static bool CanChangeScope(
        ApprovalBody? body,
        OrganisationRegistrationType from,
        UserOrgStatus organisationStatus,
        OrganisationRegistrationType to,
        ApprovalBody? organisationApprovalBody
    ) =>
        from != to
        && GetPermittedActions(body, from, organisationStatus, organisationApprovalBody)
            .Contains(OrganisationRegistrationAction.ChangeScope)
        && (organisationStatus != UserOrgStatus.Active || to == ActiveScopeChangeTarget(from));

    // Medicines and vaccines, and horizon scanning, can't be changed once active.
    private static OrganisationRegistrationType? ActiveScopeChangeTarget(
        OrganisationRegistrationType type
    ) =>
        type switch
        {
            OrganisationRegistrationType.TreatmentMedicines
            or OrganisationRegistrationType.PreventativeVaccines =>
                OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
            OrganisationRegistrationType.StrategicReporting =>
                OrganisationRegistrationType.HorizonScanning,
            _ => null,
        };
}
