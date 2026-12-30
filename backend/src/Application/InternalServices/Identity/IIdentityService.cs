global using IdentityAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.IdentityAuthenticationError
>;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Persistence.Entities.Identity;
using CreateNewUserResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.CreateNewUserError>;
using RefreshAuthenticationTokenResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;
using UpdatePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.UpdatePasswordError>;

namespace UKPS.Api.Application.InternalServices.Identity;

internal interface IIdentityService
{
    Task<AssociateSoftwareTokenResult> AssociateSoftwareToken(
        SessionIdentifier sessionIdentifier,
        CancellationToken cancellationToken
    );

    Task<CreateNewUserResult> CreateNewUser(
        CognitoUsername cognitoUsername,
        string email,
        CancellationToken cancellationToken
    );

    Task DeleteUser(CognitoUsername cognitoUsername, CancellationToken cancellationToken);

    Task<IdentityAuthenticationResult> InitiateAuthentication(
        CognitoUsername cognitoUsername,
        string newPassword,
        MfaMethod? preferredMfaMethod,
        CancellationToken cancellationToken
    );

    Task MarkEmailAsVerified(CognitoUsername cognitoUsername, CancellationToken cancellationToken);
    Task<RefreshAuthenticationTokenResult> RefreshAuthenticationToken(
        string refreshToken,
        CancellationToken cancellationToken
    );

    Task RevokeRefreshToken(string refreshToken, CancellationToken cancellationToken);

    Task<IdentityAuthenticationResult> RespondToMultiFactorAuthenticationChallenge(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        MfaMethod? mfaMethod,
        CancellationToken cancellationToken
    );

    Task<AuthenticationCredentialsDto> RespondToSmsMultiFactorAuthenticationChallenge(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        CancellationToken cancellationToken
    );

    Task<UpdatePasswordResult> UpdatePassword(
        CognitoUsername cognitoUsername,
        string newPassword,
        CancellationToken cancellationToken
    );
    Task UpdateUserEmail(
        CognitoUsername cognitoUsername,
        string updatedEmail,
        CancellationToken cancellationToken
    );

    Task VerifySoftwareTokenWithAccessToken(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    );

    Task<AuthenticationCredentialsDto> VerifySoftwareTokenWithSession(
        CognitoUsername cognitoUsername,
        string authenticationSession,
        string code,
        CancellationToken cancellationToken
    );

    Task<bool> SendForgottenPasswordCommand(
        CognitoUsername username,
        CancellationToken cancellationToken
    );

    Task<ConfirmNewPasswordResult> ConfirmNewPassword(
        CognitoUsername username,
        string confirmationCode,
        string newPassword,
        CancellationToken cancellationToken
    );

    Task SetUserPhoneNumber(
        CognitoUsername cognitoUsername,
        string phoneNumber,
        CancellationToken cancellationToken
    );

    Task<bool> IsPhoneNumberVerified(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    );

    Task<UserMfaDetails?> GetUserMfaDetails(
        CognitoUsername cognitoUsername,
        CancellationToken cancellationToken
    );

    Task SetUserMfaPreference(
        CognitoUsername cognitoUsername,
        MfaOptions options,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Disables every MFA factor for the user, removes their MFA phone number and signs them out
    /// everywhere, so their next sign-in returns the MFA setup challenge.
    /// </summary>
    /// <returns><c>false</c> when the user does not exist in the identity provider.</returns>
    Task<bool> ResetUserMfa(CognitoUsername cognitoUsername, CancellationToken cancellationToken);

    /// <summary>
    /// Disables SMS MFA and removes the phone number. Does nothing when there is no number.
    /// </summary>
    Task RemoveMfaPhoneNumber(CognitoUsername cognitoUsername, CancellationToken cancellationToken);

    Task<SendSmsVerificationCodeResult> InitiateUserPhoneNumberChange(
        CognitoUsername cognitoUsername,
        string phoneNumber,
        CancellationToken cancellationToken
    );

    Task<SendSmsVerificationCodeResult> SendUserPhoneNumberVerificationCode(
        string accessToken,
        CancellationToken cancellationToken
    );

    Task VerifyUserPhoneNumber(
        string accessToken,
        string code,
        CancellationToken cancellationToken
    );

    Task<ChangePasswordResult> ChangePassword(
        string accessToken,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Signs the user out of every device by revoking all of their refresh tokens in Cognito.
    /// Failures are logged rather than thrown.
    /// </summary>
    Task GlobalSignOut(string accessToken, CancellationToken cancellationToken);
}
