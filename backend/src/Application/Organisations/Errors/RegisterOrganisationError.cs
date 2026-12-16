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
    /// An approved organisation already has the same name, ignoring case. Registrations awaiting
    /// review do not hold their name.
    /// </summary>
    public sealed record OrganisationNameConflict() : RegisterOrganisationError;
}
