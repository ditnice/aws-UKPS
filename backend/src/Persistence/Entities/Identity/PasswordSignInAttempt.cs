using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace UKPS.Api.Persistence.Entities.Identity;

internal sealed class PasswordSignInAttempt
{
    public int Id { get; init; }
    public required int UserId { get; init; }
    public DateTime? PasswordCheckPassedAt { get; private set; }
    public DateTime? MfaCompletedAt { get; private set; }
    public string? SessionHash { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public uint Version { get; private set; }

    // Starts a new sign-in attempt, so any MFA from a previous session no longer counts.
    public void MarkPasswordChecked(string authenticationSession, DateTime now)
    {
        SessionHash = Hash(authenticationSession);
        PasswordCheckPassedAt = now;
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

    public bool CompletedSignInAfter(DateTime? cutoff) =>
        PasswordCheckPassedAt is { } passwordCheckPassedAt
        && MfaCompletedAt is { } mfaCompletedAt
        && (cutoff is null || (passwordCheckPassedAt > cutoff && mfaCompletedAt > cutoff));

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
