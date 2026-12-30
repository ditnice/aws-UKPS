using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;

namespace UKPS.Api.Application.Authentication;

/// <summary>
/// Lets users who can no longer use their MFA device reset it themselves.
/// </summary>
public interface IMfaRecoveryService
{
    /// <summary>
    /// Emails an MFA reset link to the user if they are eligible. Returns nothing, so that callers
    /// cannot reveal whether an account exists.
    /// </summary>
    /// <param name="command">The command identifying the user.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task RequestMfaReset(RequestMfaResetCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Uses an emailed link to reset the user's MFA and end their sessions, so that they must set
    /// up MFA again the next time they sign in.
    /// </summary>
    /// <param name="command">The link's token and the user's credentials.</param>
    /// <param name="cancellationToken">
    /// The token used to cancel the operation. Ignored once the link has been used up.
    /// </param>
    /// <returns>A successful result, or the reason the reset was refused.</returns>
    Task<Result<CompleteMfaResetError>> CompleteMfaReset(
        CompleteMfaResetCommand command,
        CancellationToken cancellationToken
    );
}
