using UKPS.Api.Application.Authentication.Dtos;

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
}
