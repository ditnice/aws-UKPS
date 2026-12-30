using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace UKPS.Api.Persistence.Entities.Identity;

// Written by a single-statement upsert in MfaRecoveryService.
internal sealed class UserMfaResetToken
{
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public int UserId { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public User? User { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public string TokenHash { get; private set; } = null!;

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime IssuedAt { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime ExpiresAt { get; private set; }

    internal static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
