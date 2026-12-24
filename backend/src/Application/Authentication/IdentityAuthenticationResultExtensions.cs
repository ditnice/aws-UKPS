using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.InternalServices.Identity;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

internal static class IdentityAuthenticationResultExtensions
{
    public static InitiatedAuthenticationResult ToInitiatedAuthenticationResult(
        this IdentityAuthenticationResult result
    )
    {
        return result.Match(
            onOk: InitiatedAuthenticationResult.Ok,
            onErr: error =>
                InitiatedAuthenticationResult.Err(
                    error.Match<InitiateAuthenticationError>(
                        unauthorised: () => new InitiateAuthenticationError.Unauthorised(),
                        verificationRequired: () =>
                            new InitiateAuthenticationError.VerificationRequired(),
                        challenge: c => new InitiateAuthenticationError.Challenge
                        {
                            ChallengeType = c.ChallengeType,
                            AuthenticationSession = c.AuthenticationSession,
                            OtpAuthUri = c.OtpAuthUri,
                            AlternativeMfaMethods = c
                                .AlternativeMfaMethods?.Select<MfaMethod, AuthenticationAction>(x =>
                                    x
                                )
                                .ToArray(),
                        },
                        pendingEmailExpired: () =>
                            new InitiateAuthenticationError.PendingEmailExpired()
                    )
                )
        );
    }
}
