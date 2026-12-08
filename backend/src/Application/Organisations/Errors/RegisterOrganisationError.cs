namespace UKPS.Api.Application.Organisations.Errors;

/// <summary>
/// Represents an error that can occur when an organisation registers.
/// </summary>
public abstract record RegisterOrganisationError
{
    /// <summary>
    /// Prevents external inheritance of the <see cref="RegisterOrganisationError"/> record.
    /// </summary>
    private protected RegisterOrganisationError() { }

    /// <summary>
    /// An organisation with the same name, ignoring case, already exists or is awaiting review.
    /// </summary>
    public sealed record OrganisationNameConflict() : RegisterOrganisationError;
}
