using Microsoft.EntityFrameworkCore;
using UKPS.Api.Persistence;

namespace UKPS.Api.Application.Organisations;

internal static class OrganisationNameLock
{
    /// <summary>
    /// Waits for any other registration or decision under the given name, ignoring case and
    /// surrounding spaces, then holds the name until the current transaction ends. Unlike a row
    /// lock, this also covers organisations that are yet to be added.
    /// </summary>
    public static Task LockOrganisationName(
        this AppDbContext dbContext,
        string organisationName,
        CancellationToken cancellationToken
    ) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended(ukps.normalise_organisation_name({organisationName}), 0))",
            cancellationToken
        );
}
