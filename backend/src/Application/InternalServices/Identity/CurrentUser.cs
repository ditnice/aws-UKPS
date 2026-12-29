using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Represents the information of the current user of the system.
/// </summary>
public sealed record CurrentUser
{
    /// <summary>
    /// Gets the username of the current user in Amazon Cognito.
    /// </summary>
    public required CognitoUsername CognitoUsername { get; init; }

    /// <summary>
    /// Gets the identifier of the organisation associated with the current user.
    /// </summary>
    public required int OrganisationId { get; init; }

    /// <summary>
    /// Gets the role of the current user within the system.
    /// </summary>
    public required UserRole UserRole { get; init; }

    /// <summary>
    /// Gets the organisation type associated with the current user.
    /// </summary>
    public required OrganisationType OrganisationType { get; init; }

    /// <summary>
    /// The email address of the current user.
    /// </summary>
    public required string Email { get; init; }

    /// <summary>
    /// Gets the identifier of the current sign-in session. Stays the same when tokens are refreshed.
    /// </summary>
    public required CognitoSessionId CurrentSessionId { get; init; }

    /// <summary>
    /// Gets the identifiers of the organisations the current user can select.
    /// </summary>
    public IReadOnlyCollection<int> SelectableOrganisationIds { get; init; } = [];

    /// <summary>
    /// Gets the approval body the current user acts for, when their selected organisation is
    /// one.
    /// </summary>
    public ApprovalBody? ApprovalBody { get; init; }
}
