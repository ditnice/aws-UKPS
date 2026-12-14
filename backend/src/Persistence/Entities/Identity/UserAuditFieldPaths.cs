namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// The field paths stored on user audit rows. These are fixed strings rather than
/// <see langword="nameof"/> so renaming a property doesn't change the keys of existing history.
/// </summary>
internal static class UserAuditFieldPaths
{
    public const string Title = "Title";
    public const string FullName = "FullName";
    public const string JobTitle = "JobTitle";
    public const string WorkTelephone = "WorkTelephone";
    public const string WorkEmail = "WorkEmail";

    // Membership changes, recorded with the membership's organisation.
    public const string MembershipStatus = "Membership.Status";
    public const string MembershipUserRole = "Membership.UserRole";

    public static readonly string[] PersonalFields =
    [
        Title,
        FullName,
        JobTitle,
        WorkTelephone,
        WorkEmail,
    ];
}
