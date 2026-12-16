using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UKPS.Api.Persistence.Configurations;

internal static class ConstraintExceptions
{
    public static bool IsUniqueEmailException(DbUpdateException updateException)
    {
        return UpdateExceptionMatchesConstraint(
            updateException,
            ConstraintNames.UserUniqueNormalisedEmail
        );
    }

    public static bool IsUniqueOrganisationNameException(DbUpdateException updateException)
    {
        return UpdateExceptionMatchesConstraint(
            updateException,
            ConstraintNames.OrganisationUniqueNormalisedName
        );
    }

    // A user can watch a record only once, so a second insert of the same pair breaks the key.
    public static bool IsDuplicateWatchlistEntryException(DbUpdateException updateException)
    {
        return UpdateExceptionMatchesConstraint(
            updateException,
            ConstraintNames.RecordWatchlistPrimaryKey
        );
    }

    // Onboarding writes a membership and an audit row for the organisation, and either insert
    // can be the one that finds it missing.
    public static bool IsMissingOrganisationException(DbUpdateException updateException)
    {
        return UpdateExceptionMatchesConstraint(
                updateException,
                ConstraintNames.UserMembershipRequiresOrganisation
            )
            || UpdateExceptionMatchesConstraint(
                updateException,
                ConstraintNames.UserAuditRequiresOrganisation
            );
    }

    private static bool UpdateExceptionMatchesConstraint(
        DbUpdateException updateException,
        string constraint
    )
    {
        return updateException.InnerException is PostgresException postgresException
            && string.Equals(
                postgresException.ConstraintName,
                constraint,
                StringComparison.Ordinal
            );
    }
}
