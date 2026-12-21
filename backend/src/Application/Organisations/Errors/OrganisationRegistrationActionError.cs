namespace UKPS.Api.Application.Organisations.Errors;

/// <summary>
/// Errors that can occur when an approval body acts on a registration request.
/// </summary>
public abstract record OrganisationRegistrationActionError
{
    /// <summary>
    /// The caller isn't acting for an approval body.
    /// </summary>
    internal sealed record NotAllowed() : OrganisationRegistrationActionError;

    /// <summary>
    /// The request doesn't exist, or the body can't see it.
    /// </summary>
    internal sealed record NotFound() : OrganisationRegistrationActionError;

    /// <summary>
    /// The body can't take this action on the request as it now stands: the organisation's
    /// status or scope doesn't allow it, or the request is frozen.
    /// </summary>
    internal sealed record NotPermitted() : OrganisationRegistrationActionError;

    /// <summary>
    /// Approving would give the organisation a name another organisation already holds.
    /// </summary>
    internal sealed record OrganisationNameConflict() : OrganisationRegistrationActionError;
}
