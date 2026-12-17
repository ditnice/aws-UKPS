using System.Diagnostics.CodeAnalysis;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// Whether the user has signed in since their password was last set. Kept off <see cref="User"/>
/// so writing it never changes the user's row version. Written only by SQL upserts in
/// <see cref="AppDbContext"/>; a missing row means no sign-in has been recorded.
/// </summary>
internal sealed class UserPasswordSignIn
{
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public int UserId { get; private set; }

    /// <summary>Null when the password was set before tracking began, or outside the app.</summary>
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime? PasswordSetAt { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime? FirstSignInAt { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime? LastSignInAt { get; private set; }

    internal bool HasSignedInWithCurrentPassword => FirstSignInAt is not null;
}
