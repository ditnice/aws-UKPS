using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace UKPS.Api.Persistence.Entities.Identity;

/// <summary>
/// The single-use step-up token issued after the user last re-authenticated with their password
/// and current MFA method. Kept off <see cref="User"/> so writing it never changes the user's row
/// version. Consuming it (or a failed match) clears only <see cref="ExpiresAt"/>, so the hash still
/// identifies the token that was used; revoking sessions deletes the row.
/// </summary>
internal sealed class UserStepUpToken
{
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public int UserId { get; private set; }

    /// <summary>SHA-256 hash (lower-case hex) of the token.</summary>
    public string TokenHash { get; private set; } = null!;

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime? ExpiresAt { get; private set; }

    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime IssuedAt { get; private set; }

    /// <summary>
    /// The <c>auth_time</c> of the session that earned the token. The token only works in that
    /// session, so it cannot outlive it, and revoking the session also rejects a token it was
    /// still earning when the revocation landed.
    /// </summary>
    [SuppressMessage("Minor Code Smell", "S1144", Justification = "Set by EF Core.")]
    public DateTime? SessionAuthenticatedAt { get; private set; }

    /// <summary>
    /// Whether <paramref name="tokenHash"/> matches this token, it was earned in the current
    /// session, and it has not expired, been consumed or been revoked. This does not consume it:
    /// issuing and consuming are single-row statements in <c>ReauthenticationService</c>.
    /// </summary>
    /// <remarks>
    /// Revoking deletes the row, but a verification already in progress can write a token after
    /// that delete, so the session it was earned in is checked against the cutoff here too, as
    /// <see cref="User.IsSessionRevoked"/> does for access tokens.
    /// </remarks>
    internal bool IsValid(
        string tokenHash,
        DateTime now,
        DateTime? tokensValidAfter,
        DateTime? currentSessionAuthenticatedAt
    ) =>
        ExpiresAt is { } expiresAt
        && now < expiresAt
        && SessionAuthenticatedAt is { } authenticatedAt
        && authenticatedAt == currentSessionAuthenticatedAt
        && (tokensValidAfter is not { } cutoff || authenticatedAt > cutoff)
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(TokenHash),
            Encoding.UTF8.GetBytes(tokenHash)
        );
}
