global using ChangePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.ChangePasswordError>;
global using InitiateSmsMfaUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.InitiateSmsMfaUpdateError>;
global using InitiateUpdateMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.MultiFactorAuthenticationUpdateDto,
    UKPS.Api.Application.Authentication.Errors.InitiateMultiFactorAuthenticationUpdateError
>;
global using SendSmsVerificationCodeResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.SendSmsVerificationCodeError>;
global using VerifyMultiFactorAuthenticationUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationUpdateError>;
global using VerifySmsMfaUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.VerifySmsMfaUpdateError>;
using UKPS.Api.Application.Authentication.Dtos;
using ResendSetupTokenResult = UKPS.Api.Application.Common.Result<
    System.Guid,
    UKPS.Api.Application.Authentication.Errors.ResendSetupTokenError
>;
using SetupSmsMfaResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.SmsMultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.SetupSmsMfaError
>;
using SetupTokenValidationResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.SetupTokenValidationError>;
using SetupUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.UserSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifySmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

/// <summary>
/// Provides administration operations related to user authorisation and setup token validation.
/// </summary>
public interface IIdentityAdministrationService
{
    /// <summary>
    /// Validates whether a setup token is valid and can be used for authorisation.
    /// </summary>
    /// <param name="setupToken">The setup token to validate.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>
    /// A result indicating whether the setup token is valid or the reason validation failed.
    /// </returns>
    Task<SetupTokenValidationResult> Validate(Guid setupToken, CancellationToken cancellationToken);

    /// <summary>
    /// Reissues an expired setup token and emails a new setup link to the user's
    /// registered email address.
    /// </summary>
    /// <param name="command">
    /// The command identifying the record to reissue, by either its expired setup
    /// token or a correlation id returned from a previous resend.
    /// </param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>
    /// A result containing the new correlation id if a new setup link was sent, or
    /// the reason it could not be.
    /// </returns>
    Task<ResendSetupTokenResult> ResendSetupToken(
        ResendSetupTokenCommand command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Completes the user setup process by validating the setup command and creating
    /// the user's credentials.
    /// </summary>
    /// <param name="command">The command containing the setup token and new password details.</param>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>
    /// The set-up user's sign-in details, or the reason setup failed.
    /// </returns>
    Task<SetupUserResult> SetupUser(SetupUserCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Initiates the process of updating the multi-factor authentication (MFA)
    /// configuration for the user identified by the supplied access token.
    /// </summary>
    /// <param name="accessToken">
    /// A valid access token identifying the authenticated user whose MFA
    /// configuration is to be updated.
    /// </param>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the asynchronous operation.
    /// </param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result is an
    /// <see cref="InitiateUpdateMultiFactorAuthenticationResult"/> containing the
    /// outcome of the initiation, including any information needed to complete the
    /// MFA update.
    /// </returns>
    /// <exception cref="ArgumentException">
    /// Thrown when <paramref name="accessToken"/> is <c>null</c>, empty, or whitespace.
    /// </exception>
    Task<InitiateUpdateMultiFactorAuthenticationResult> InitiateUpdateMultiFactorAuthentication(
        string accessToken,
        string? stepUpToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Initiates an update of the phone number used for SMS multi-factor authentication
    /// for the user identified by the supplied access token.
    /// </summary>
    /// <param name="accessToken">A valid access token identifying the authenticated user.</param>
    /// <param name="phoneNumber">The new phone number to use.</param>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A successful result when a verification code has been sent to the new phone number;
    /// otherwise, an error describing why the code could not be sent.
    /// </returns>
    /// <remarks>
    /// The step-up token is restored afterwards, so the user can send a code to another number
    /// without re-authenticating. It is used up by
    /// <see cref="VerifyUpdateSmsMultiFactorAuthentication"/>.
    /// </remarks>
    Task<InitiateSmsMfaUpdateResult> InitiateUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string phoneNumber,
        string? stepUpToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Sends a new verification code to the phone number awaiting confirmation for the
    /// user identified by the supplied access token.
    /// </summary>
    /// <param name="accessToken">A valid access token identifying the authenticated user.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A successful result when a verification code has been sent; otherwise, an error
    /// describing why the code could not be sent.
    /// </returns>
    Task<SendSmsVerificationCodeResult> ResendSmsMultiFactorAuthenticationCode(
        string accessToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Verifies an update of the phone number used for SMS multi-factor authentication
    /// for the user identified by the supplied access token.
    /// </summary>
    /// <param name="accessToken">A valid access token identifying the authenticated user.</param>
    /// <param name="code">The verification code sent to the new phone number.</param>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A successful result when the phone number has been changed; otherwise, an error
    /// describing why it was not.
    /// </returns>
    Task<VerifySmsMfaUpdateResult> VerifyUpdateSmsMultiFactorAuthentication(
        string accessToken,
        string code,
        string? stepUpToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Changes the password of the user identified by the supplied access token, and
    /// sends them a security notification email when the change succeeds.
    /// </summary>
    /// <param name="accessToken">A valid access token identifying the authenticated user.</param>
    /// <param name="command">The user's current password and the new password.</param>
    /// <param name="stepUpToken">The step-up token from re-authentication.</param>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    /// <returns>
    /// A successful result when the password has been changed; otherwise, an error
    /// describing why the password could not be changed.
    /// </returns>
    Task<ChangePasswordResult> ChangePassword(
        string accessToken,
        ChangePasswordCommand command,
        string? stepUpToken,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Verifies a pending multi-factor authentication (MFA) update for the user identified by the supplied access token.
    /// </summary>
    /// <param name="accessToken">
    /// The access token identifying and authorizing the user whose MFA update is being verified.
    /// </param>
    /// <param name="command">
    /// The command containing the details required to verify the MFA update, such as the verification code.
    /// </param>
    /// <param name="cancellationToken">
    /// A token that can be used to cancel the operation.
    /// </param>
    /// <returns>
    /// A task that represents the asynchronous operation. The task result is a
    /// <see cref="VerifyMultiFactorAuthenticationUpdateResult"/> describing the outcome of the verification.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when the operation is canceled via <paramref name="cancellationToken"/>.
    /// </exception>
    Task<VerifyMultiFactorAuthenticationUpdateResult> VerifyMultiFactorAuthenticationUpdate(
        string accessToken,
        VerifyMultiFactorAuthenticationUpdateCommand command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Sets up SMS multi-factor authentication for a user.
    /// </summary>
    /// <param name="command">
    /// The command containing the setup token and phone number required to set up
    /// SMS MFA.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel the operation.
    /// </param>
    /// <returns>
    /// A task representing the asynchronous setup operation.
    /// </returns>
    Task<SetupSmsMfaResult> SetupSmsMfa(
        SetupSmsMfaCommand command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Verifies SMS multi-factor authentication setup.
    /// </summary>
    /// <param name="command">
    /// The command containing the setup token, authentication code, and authentication
    /// session required to verify the SMS MFA configuration.
    /// </param>
    /// <param name="cancellationToken">
    /// The token used to cancel the operation.
    /// </param>
    /// <returns>
    /// A task representing the asynchronous verification operation.
    /// </returns>
    Task<VerifySmsMultiFactorAuthenticationResult> VerifySmsMultiFactorAuthentication(
        VerifySmsMultiFactorAuthenticationCommand command,
        CancellationToken cancellationToken
    );
}
