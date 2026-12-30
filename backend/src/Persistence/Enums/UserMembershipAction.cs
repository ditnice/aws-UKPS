namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Defines the actions that can be performed on a user or their membership.
/// </summary>
public enum UserMembershipAction
{
    /// <summary>
    /// Approves the user's membership.
    /// </summary>
    ApproveMembership = 0,

    /// <summary>
    /// Rejects the user's membership.
    /// </summary>
    RejectMembership = 1,

    /// <summary>
    /// Deactivates the user's membership.
    /// </summary>
    DeactivateMembership = 2,

    /// <summary>
    /// Reactivates the user's membership.
    /// </summary>
    ReactivateMembership = 3,

    /// <summary>
    /// Allows the user's role to be edited.
    /// </summary>
    EditUserRole = 4,

    /// <summary>
    /// Removes the user globally across all organisations. Only Super users may perform it.
    /// </summary>
    RemoveUser = 5,

    /// <summary>
    /// Manages the user's details and sign in methods
    /// </summary>
    ManageUserDetails = 6,

    /// <summary>
    /// Resends the invitation to a user who hasn't set up their account yet.
    /// </summary>
    ResendInvitation = 7,
}
