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

    public DateTime? ApprovedAt { get; set; }
    public int? ApprovedByUserId { get; set; }
    public DateTime? RejectedAt { get; set; }
    public int? RejectedByUserId { get; set; }
    public string? RejectionReason { get; set; }
    public int? ResultingChampionUserId { get; set; }
    public required DateTime CreatedAt { get; init; }

    // Navigation
    public Organisation? Organisation { get; init; }
    public User? ApprovedByUser { get; set; }
    public User? RejectedByUser { get; set; }
    public User? ResultingChampionUser { get; set; }
}
