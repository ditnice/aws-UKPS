namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// The status of an organisation, or of a user's access to one. Each value means the same thing
/// for both; some only ever apply to one of them.
/// </summary>
public enum UserOrgStatus
{
    /// <summary>
    /// Access has been asked for and awaits review: an organisation's latest registration
    /// request, or a user's request to join.
    /// </summary>
    RequestedAccess = 0,

    /// <summary>
    /// Access is granted, but the account that will use it isn't set up yet: an invited or
    /// approved user, or an organisation whose agreement is signed but whose champion hasn't
    /// set up their account.
    /// </summary>
    AwaitingSetup = 1,

    /// <summary>Access is granted and set up.</summary>
    Active = 2,

    /// <summary>The request for access was rejected.</summary>
    Rejected = 3,

    /// <summary>Users only. A membership that hasn't been used recently; it is still enabled.</summary>
    Inactive = 4,

    /// <summary>Users only. A membership a champion or super user has turned off; it can be reactivated.</summary>
    Deactivated = 5,

    /// <summary>
    /// Access has been taken away. Terminal for a user. NICE can restore an organisation's.
    /// </summary>
    Removed = 6,

    /// <summary>
    /// Organisations only. The registration is approved and the agreement awaits signature.
    /// </summary>
    ApprovedPendingSignature = 7,
}
