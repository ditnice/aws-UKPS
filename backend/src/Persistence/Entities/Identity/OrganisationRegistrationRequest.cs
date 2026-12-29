using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// One attempt by an organisation to register: who is asking, who will sign the user agreement,
/// and the reviewer's decision. The organisation's own details are on <see cref="Organisation"/>.
/// </summary>
internal sealed class OrganisationRegistrationRequest
{
    public int Id { get; init; }
    public int OrganisationId { get; init; }

    // The person registering, who is invited as the champion once the agreement is signed.
    public required string ChampionFullName { get; init; }
    public required string ChampionEmail { get; init; }
    public required string ChampionTelephone { get; init; }

    // Copied onto each agreement when it is sent.
    public required string SignatoryName { get; init; }
    public required string SignatoryEmail { get; init; }
    public required string SignatoryJobTitle { get; init; }

    // The scope this request is reviewed under. It changes with the organisation's until the
    // request is approved or superseded, then stays fixed, so the bodies it was relevant to can
    // still see it after the organisation registers again with another scope.
    public required OrganisationType OrganisationType { get; set; }
    public required PharmaceuticalEntity AllowedPharmaceuticalEntity { get; set; }

    public RegistrationRequestStatus Status { get; set; }

    // A NICE overturn keeps the rejection and adds the approval, so both can be set, rejection
    // first. An approval is never followed by a rejection.
    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public ApprovalBody? ApprovedByApprovalBody { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public ApprovalBody? RejectedByApprovalBody { get; set; }
    public int? ResultingChampionUserId { get; set; }
    public required DateTime CreatedAt { get; init; }

    // Navigation
    public Organisation? Organisation { get; init; }
    public User? ApprovedByUser { get; set; }
    public User? RejectedByUser { get; set; }
    public User? ResultingChampionUser { get; set; }

    // A request's scope follows the organisation's until it is approved or superseded.
    internal bool ScopeFollowsOrganisation =>
        Status is RegistrationRequestStatus.Pending or RegistrationRequestStatus.Rejected;

    // An overturn keeps the rejection, so a rejected request gains an approval.

    internal void Approve(ApprovalBody body, int reviewerId, DateTime now)
    {
        Status = RegistrationRequestStatus.Approved;
        ApprovedAt = now;
        ApprovedByUserId = reviewerId;
        ApprovedByApprovalBody = body;
    }

    internal void Reject(ApprovalBody body, int reviewerId, DateTime now)
    {
        Status = RegistrationRequestStatus.Rejected;
        RejectedAt = now;
        RejectedByUserId = reviewerId;
        RejectedByApprovalBody = body;
    }

    // Keeps any rejection: a pending request is superseded without a decision.
    internal void Supersede() => Status = RegistrationRequestStatus.Superseded;
}
