using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Application.Organisations;

internal static class OrganisationQueryExtensions
{
    /// <summary>
    /// Organisations with the given name, ignoring case and surrounding spaces. The unique index
    /// on the normalised name backs this up when two requests race.
    /// </summary>
    public static IQueryable<Organisation> WithName(
        this IQueryable<Organisation> organisations,
        string organisationName
    )
    {
        // An exact match, ignoring case: the name is escaped so it has no wildcards.
        string namePattern = Helpers.EscapeLikePattern(organisationName.Trim());
        return organisations.Where(o =>
            EF.Functions.ILike(o.OrganisationName.Trim(), namePattern, "\\")
        );
    }
}
