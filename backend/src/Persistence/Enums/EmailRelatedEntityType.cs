namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// The kind of entity an audited email was about.
/// </summary>
public enum EmailRelatedEntityType
{
    /// <summary>A record, e.g. one that was approved.</summary>
    Record = 0,

    /// <summary>An organisation the recipient is a member of.</summary>
    Organisation = 1,

    /// <summary>A user registration request.</summary>
    UserRegistration = 2,

    /// <summary>An organisation registration request.</summary>
    OrganisationRegistration = 3,
}
