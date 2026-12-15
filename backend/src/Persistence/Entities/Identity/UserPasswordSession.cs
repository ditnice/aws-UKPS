using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// A Cognito session whose password was accepted and is waiting on MFA. Kept off <see cref="User"/>
/// so concurrent sign-ins never conflict on the user's row version.
/// </summary>
internal sealed class UserPasswordSession
{
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public int UserId { get; private set; }

    public string SessionHash { get; private set; } = null!;

    /// <summary>
    /// The <see cref="User.PasswordVersion"/> read before Cognito checked the password, so a row
    /// written after a password change still does not count.
    /// </summary>
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public int PasswordVersion { get; private set; }

    /// <summary>
    /// Taken before Cognito checked the password. A check that started after
    /// <see cref="User.PasswordChangedAt"/> used the new password, even if the old version was read.
    /// </summary>
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime CheckStartedAt { get; private set; }

    internal static string Hash(string authenticationSession) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(authenticationSession)));
}
