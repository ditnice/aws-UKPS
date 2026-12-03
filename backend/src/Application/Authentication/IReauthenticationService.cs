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
    /// Consumes the signed-in user's step-up token. The stored token is used up whether or not
    /// <paramref name="stepUpToken"/> matches.
    /// </summary>
    /// <remarks>
    /// This updates the user's row directly, which changes its row version. Call it before
    /// loading the user for the protected change, or a tracked copy loaded earlier will fail
    /// its own save with a concurrency conflict.
    /// </remarks>
    /// <returns><see langword="true"/> if the token matched and had not expired.</returns>
    Task<bool> TryConsumeStepUpToken(string? stepUpToken, CancellationToken cancellationToken);
}
