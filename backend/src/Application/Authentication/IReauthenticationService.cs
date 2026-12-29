global using CompleteReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.StepUpTokenDto,
    UKPS.Api.Application.Authentication.Errors.CompleteReauthenticationError
>;
global using StartReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.ReauthenticationChallengeDto,
    UKPS.Api.Application.Authentication.Errors.StartReauthenticationError
>;
using UKPS.Api.Application.Authentication.Dtos;

namespace UKPS.Api.Application.Authentication;

/// <summary>
/// Makes the signed-in user prove both factors again (password, then a code from their current
/// MFA method) before a sensitive change, and issues a short-lived, single-use step-up token
/// that the protected action consumes.
/// </summary>
public interface IReauthenticationService
{
    /// <summary>
    /// Checks the signed-in user's password and starts a challenge against their current MFA
    /// method. For SMS users this sends the code.
    /// </summary>
    Task<StartReauthenticationResult> Start(
        StartReauthenticationCommand command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Answers the MFA challenge and, if the code is right, issues a step-up token.
    /// Any earlier step-up token for the user is replaced.
    /// </summary>
    Task<CompleteReauthenticationResult> Complete(
        CompleteReauthenticationCommand command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Whether <paramref name="stepUpToken"/> is the signed-in user's live step-up token. Nothing
    /// is consumed, so this only decides whether to show a protected page. The protected action
    /// must still call <see cref="TryConsumeStepUpToken"/>.
    /// </summary>
    Task<bool> IsStepUpTokenValid(string? stepUpToken, CancellationToken cancellationToken);

    /// <summary>
    /// Consumes the signed-in user's step-up token. The stored token is used up whether or not
    /// <paramref name="stepUpToken"/> matches.
    /// </summary>
    /// <remarks>
    /// Call it after any checks that have no side effects and immediately before the first change,
    /// so a refused request does not cost the user their token.
    /// </remarks>
    /// <returns>
    /// Proof of consumption if the token matched and had not expired; otherwise
    /// <see langword="null"/>.
    /// </returns>
    Task<ConsumedStepUpToken?> TryConsumeStepUpToken(
        string? stepUpToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Puts back a step-up token this request consumed, for when the protected action failed
    /// without making its change (for example, Cognito refused the request). The token keeps
    /// its original expiry. Nothing is restored if another token has been issued since, even
    /// if that token has itself been consumed.
    /// </summary>
    /// <returns>Whether the token was restored.</returns>
    /// <remarks>
    /// This always runs to completion, even if the request has been cancelled: otherwise a
    /// failed action would still cost the user their token.
    /// </remarks>
    Task<bool> RestoreStepUpToken(ConsumedStepUpToken consumed);

    /// <summary>
    /// Clears a step-up token this action consumed (and restored), for an action that keeps the
    /// token through several requests and uses it up only once the change is complete. Nothing
    /// is cleared if another token has been issued since.
    /// </summary>
    /// <remarks>
    /// This always runs to completion, even if the request has been cancelled.
    /// </remarks>
    Task ClearStepUpToken(ConsumedStepUpToken consumed);
}
