namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// The fields an approval body's list of registration requests can be sorted by.
/// </summary>
public enum GetOrganisationRegistrationsSortValue
{
    /// <summary>When the request was made.</summary>
    SubmittedAt = 0,

    /// <summary>The organisation's name, alphabetically.</summary>
    OrganisationName = 1,

    /// <summary>The status, alphabetically by its label.</summary>
    Status = 2,

    /// <summary>The champion's email address, alphabetically.</summary>
    ChampionEmail = 3,

    /// <summary>The champion's full name, alphabetically.</summary>
    ChampionFullName = 4,

    /// <summary>
    /// The registration type: horizon scanning, strategic reporting, preventative vaccines,
    /// treatment medicines, then both medicines and vaccines.
    /// </summary>
    OrganisationType = 5,
}
