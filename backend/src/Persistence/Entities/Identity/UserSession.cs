using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class UserSession
{
    public required int UserId { get; init; }
    public DateTime? PasswordCheckPassedAt { get; private set; }
    public DateTime? MfaCompletedAt { get; private set; }
    public string? SessionHash { get; private set; }
    public bool SignedInWithCurrentPassword =>
        PasswordCheckPassedAt is not null && MfaCompletedAt is not null;

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public uint Version { get; private set; }

    // Starts a new sign-in attempt, so any MFA from a previous session no longer counts.
    public void MarkPasswordChecked(string authenticationSession, DateTime now)
    {
        SessionHash = Hash(authenticationSession);
        PasswordCheckPassedAt = now;
        MfaCompletedAt = null;
    }

    public void Reset()
    {
        SessionHash = null;
        PasswordCheckPassedAt = null;
        MfaCompletedAt = null;
    }

    // MFA only counts when completed in the same session the password check passed in.
    public bool MarkMfaCompleted(string authenticationSession, DateTime now)
    {
        if (PasswordCheckPassedAt is null || !MatchesSession(authenticationSession))
        {
            return false;
        }

        MfaCompletedAt = now;
        return true;
    }

    internal static string Hash(string authenticationSession)
    {
        var bytes = Encoding.UTF8.GetBytes(authenticationSession);
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    private bool MatchesSession(string authenticationSession) =>
        SessionHash is not null
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(SessionHash),
            Encoding.UTF8.GetBytes(Hash(authenticationSession))
        );
}
