using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Persistence.Configurations.Identity;

/// <summary>
/// Which organisations hold their name, so that no other organisation can register or be created
/// with it.
/// </summary>
/// <remarks>
/// Only an approved organisation holds its name. Registrations awaiting review may share a name,
/// so a registration made in another organisation's name cannot block the genuine one: the
/// reviewer approves the genuine registration, and the others with its name are superseded. A
/// rejected organisation does not hold its name.
/// </remarks>
internal static class OrganisationNameRules
{
    /// <summary>
    /// The statuses of organisations that do not hold their name.
    /// </summary>
    public static readonly UserOrgStatus[] NonNameHoldingStatuses =
    [
        UserOrgStatus.RequestedAccess,
        UserOrgStatus.Rejected,
    ];

    /// <summary>
    /// The filter of the unique index on the normalised name, so that it covers only the
    /// organisations that hold their name.
    /// </summary>
    public static string NameHoldingIndexFilter =>
        $"status NOT IN ({string.Join(", ", NonNameHoldingStatuses.Select(status => (int)status))})";
}
