namespace UKPS.Api.WebApi;

/// <summary>
/// Represents the possible reasons authentication can fail after a user has been authenticated.
/// </summary>
public enum AuthenticationFailCode
{
    /// <summary>
    /// No database user exists with the authenticated user's username.
    /// </summary>
    NoDbUserExistsWithUsername = 0,

    /// <summary>
    /// The user has no organisation memberships.
    /// </summary>
    NoMembershipsForUser = 1,

    /// <summary>
    /// A selected organisation is required to continue authentication.
    /// </summary>
    SelectedOrganisationRequired = 2,

    /// <summary>
    /// The selected organisation is not valid for the authenticated user.
    /// </summary>
    SelectedOrganisationIsNotValid = 3,

    /// <summary>
    /// The user's membership for the selected organisation has been deactivated.
    /// </summary>
    MembershipDeactivated = 4,

    /// <summary>
    /// The user's membership is not in a valid state for authentication.
    /// </summary>
    MembershipNotInValidState = 5,

    /// <summary>
    /// The organisation for the user's membership is not active.
    /// </summary>
    OrganisationNotActive = 6,

    /// <summary>
    /// The user is a member of the requested organisation, but it is not their selected
    /// organisation.
    /// </summary>
    SelectedOrganisationMismatch = 7,

    /// <summary>
    /// The user must verify their pending email address before authentication can continue.
    /// </summary>
    PendingEmailRequiredVerification = 8,

    /// <summary>
    /// The pending email address used to sign in has expired and can no longer be used.
    /// </summary>
    PendingEmailExpired = 9,

    /// <summary>
    /// The access token was issued before the user's sessions were revoked, for example by a
    /// password change. The user must sign in again.
    /// </summary>
    TokenRevoked = 10,

    /// <summary>
    /// The authentication session used to respond to a challenge has expired, so the user must
    /// sign in again.
    /// </summary>
    AuthenticationSessionExpired = 11,
}
