namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// The status of a user's membership of an organisation. Values match <see cref="UserOrgStatus"/>.
/// </summary>
internal enum UserOrgMembershipStatus
{
    /// <summary>Invited or approved, but the user hasn't set up their account yet.</summary>
    AwaitingSetup = 1,

    /// <summary>Set up and in use.</summary>
    Active = 2,

    /// <summary>Not used recently; still enabled.</summary>
    Inactive = 4,

    /// <summary>Turned off by a champion or super user; can be reactivated.</summary>
    Deactivated = 5,

    /// <summary>Removed from the organisation; a terminal state.</summary>
    Removed = 6,
}
