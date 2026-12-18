namespace UKPS.Api.Application.Organisations.Errors;

/// <summary>
/// Errors that can occur when an approval body lists registration requests.
/// </summary>
public abstract record GetOrganisationRegistrationsError
{
    /// <summary>
    /// The caller isn't acting for an approval body.
    /// </summary>
    internal sealed record NotAllowed() : GetOrganisationRegistrationsError;
}
