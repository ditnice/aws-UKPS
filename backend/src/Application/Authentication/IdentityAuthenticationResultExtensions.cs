using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

internal static class IdentityAuthenticationResultExtensions
{
    public static InitiatedAuthenticationResult ToInitiatedAuthenticationResult(
        this IdentityAuthenticationResult result,
        AuthenticationOptions authenticationOptions
    )
    {
        return result.Match(
            onOk: InitiatedAuthenticationResult.Ok,
            onErr: x => MapOnError(x, authenticationOptions)
        );
    }

    public static bool IsMfaChallenge(this IdentityAuthenticationResult result) =>
        result.Match(
            onOk: _ => false,
            onErr: error =>
                error is IdentityAuthenticationError.Challenge challenge
                && IsMfaChallenge(challenge)
        );

    private static bool IsMfaChallenge(IdentityAuthenticationError.Challenge challenge) =>
        challenge.ChallengeType
            is UkpsChallengeType.MultiFactorAuthenticationRequired
                or UkpsChallengeType.SmsMultiFactorAuthenticationRequired;

    private static InitiatedAuthenticationResult MapOnError(
        IdentityAuthenticationError error,
        AuthenticationOptions authenticationOptions
    )
    {
        return InitiatedAuthenticationResult.Err(
            error.Match<InitiateAuthenticationError>(
                unauthorised: () => new InitiateAuthenticationError.Unauthorised(),
                verificationRequired: () => new InitiateAuthenticationError.VerificationRequired(),
                challenge: c => new InitiateAuthenticationError.Challenge
                {
                    ChallengeType = c.ChallengeType,
                    AuthenticationSession = c.AuthenticationSession,
                    OtpAuthUri = c.OtpAuthUri,
                    AlternativeMfaMethods = GetAlternativeActions(c, authenticationOptions),
                },
                pendingEmailExpired: () => new InitiateAuthenticationError.PendingEmailExpired()
            )
        );
    }

    private static AuthenticationAction[]? GetAlternativeActions(
        IdentityAuthenticationError.Challenge challenge,
        AuthenticationOptions authenticationOptions
    )
    {
        AuthenticationAction[]? switchActions = challenge
            .AlternativeMfaMethods?.Select(AuthenticationAction.FromMfaMethod)
            .ToArray();

        bool canResetMfa = authenticationOptions.CanSelfResetMfa && IsMfaChallenge(challenge);

        return canResetMfa
            ? [.. switchActions ?? [], new AuthenticationAction.AccountRecoveryResetMfaAction()]
            : switchActions;
    }
}
