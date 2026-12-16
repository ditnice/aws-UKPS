namespace UKPS.Api.Application.Organisations.Errors;

/// <summary>
/// Errors that can occur when an approval body views a registration request.
/// </summary>
public abstract record GetOrganisationRegistrationError
{
    /// <summary>
    /// The caller isn't acting for an approval body.
    /// </summary>
    internal sealed record NotAllowed() : GetOrganisationRegistrationError;

    /// <summary>
    /// The request doesn't exist, or the body can't see it.
    /// </summary>
    internal sealed record NotFound() : GetOrganisationRegistrationError;
}
