namespace UKPS.Api.Persistence;

/// <summary>
/// Organisation database functions that can be used inside EF Core LINQ queries. See
/// <see cref="EmailDbFunctions"/> for how these work.
/// </summary>
public static class OrganisationDbFunctions
{
    /// <summary>
    /// Normalises an organisation name, ignoring case and surrounding spaces, by calling the
    /// <c>ukps.normalise_organisation_name</c> database function. The generated
    /// <c>normalised_organisation_name</c> column uses the same function.
    /// </summary>
    /// <param name="organisationName">The organisation name to normalise.</param>
    /// <returns>The normalised organisation name, as computed by the database.</returns>
    /// <exception cref="NotSupportedException">
    /// Always thrown when the method is called outside of an EF Core query.
    /// </exception>
    public static string NormaliseName(string organisationName) =>
        throw new NotSupportedException("Translated to SQL by EF Core.");
}
