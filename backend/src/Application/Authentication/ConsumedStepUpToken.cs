namespace UKPS.Api.Application.Authentication;

/// <summary>
/// Proof that a valid step-up token was just consumed. If the protected action then fails
/// before changing anything, hand it to <see cref="IReauthenticationService.RestoreStepUpToken"/>
/// so the user can retry without re-authenticating.
/// </summary>
/// <remarks>
/// Only <see cref="ReauthenticationService"/> creates one, so a token can only be restored by
/// the request that consumed it.
/// </remarks>
public sealed record ConsumedStepUpToken
{
    internal ConsumedStepUpToken(
        int userId,
        string tokenHash,
        DateTime expiresAt,
        DateTime? tokensValidAfter
    )
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        TokensValidAfter = tokensValidAfter;
    }

    internal int UserId { get; }

    internal string TokenHash { get; }

    internal DateTime ExpiresAt { get; }

    // The user's session cutoff when the token was consumed. If it has moved since, the user's
    // sessions were revoked mid-request, and the token must stay gone.
    internal DateTime? TokensValidAfter { get; }
}
