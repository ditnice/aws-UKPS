namespace UKPS.Api.WebApi.InternalServices.Identity;

/// <summary>
/// Defines the custom claim types used by the UKPS application.
/// </summary>
internal static class UkpsClaimTypes
{
    /// <summary>
    /// The claim type representing the identifier of the organisation associated with the user.
    /// </summary>
    public const string OrganisationId = "organisation_id";

    /// <summary>
    /// The claim type representing the role assigned to the user.
    /// </summary>
    public const string UserRole = "user_role";

    /// <summary>
    /// The claim type representing the type of the user's acting organisation.
    /// </summary>
    public const string OrganisationType = "organisation_type";

    /// <summary>
    /// The claim type representing the email of the user.
    /// </summary>
    public const string Email = "email";

    /// <summary>
    /// The claim type representing the username of the user.
    /// </summary>
    public const string Username = "username";

    /// <summary>
    /// The claim type representing the user's sign-in session. Set by Cognito and shared by all
    /// tokens refreshed from the same sign-in.
    /// </summary>
    public const string SessionId = "origin_jti";

    /// <summary>
    /// The claim type indicating that the user is authenticated but an organisation could not be
    /// resolved for them. The value is the name of the relevant <see cref="AuthenticationFailCode"/>.
    /// </summary>
    public const string OrganisationSelectionFailure = "organisation_selection_failure";

    /// <summary>
    /// The claim type representing an organisation the user can select, with one claim per
    /// organisation. The value is the organisation identifier.
    /// </summary>
    public const string SelectableOrganisationId = "selectable_organisation_id";

    /// <summary>
    /// The claim type representing the approval body the user acts for. Only present when their
    /// selected organisation is an approval body.
    /// </summary>
    public const string ApprovalBody = "approval_body";
}
