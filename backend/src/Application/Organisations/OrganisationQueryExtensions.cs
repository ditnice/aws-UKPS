using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Configurations.Identity;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Organisations;

internal static class OrganisationQueryExtensions
{
    /// <summary>
    /// Organisations with the given name, ignoring case and surrounding spaces.
    /// </summary>
    public static IQueryable<Organisation> WithName(
        this IQueryable<Organisation> organisations,
        string organisationName
    )
    {
        string trimmedName = organisationName.Trim();
        return organisations.Where(o =>
            o.NormalisedOrganisationName == OrganisationDbFunctions.NormaliseName(trimmedName)
        );
    }

    /// <summary>
    /// Organisations that hold the given name, so that no other organisation can take it: those
    /// with the name that have been approved. See <see cref="OrganisationNameRules"/>.
    /// </summary>
    public static IQueryable<Organisation> WhereHoldsName(
        this IQueryable<Organisation> organisations,
        string organisationName
    ) =>
        organisations
            .WithName(organisationName)
            .Where(o => !OrganisationNameRules.NonNameHoldingStatuses.Contains(o.Status));
}
