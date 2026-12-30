using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;

namespace UKPS.Api.Application.Authentication;

internal sealed class IdentityAuthenticationResultMapper
{
    private readonly PasswordSignInTracker _passwordSignInTracker;

    public IdentityAuthenticationResultMapper(PasswordSignInTracker passwordSignInTracker)
    {
        _passwordSignInTracker = passwordSignInTracker;
    }

    public async Task<InitiatedAuthenticationResult> Map(
        IdentityAuthenticationResult result,
        int userId,
        CancellationToken cancellationToken
    )
    {
        bool canSelfResetMfa =
            IsMfaChallenge(result)
            && await _passwordSignInTracker.IsPasswordFullyVerified(userId, cancellationToken);

        return Map(result, canSelfResetMfa);
    }

    private static InitiatedAuthenticationResult Map(
        IdentityAuthenticationResult result,
        bool canSelfResetMfa
    ) =>
        result.Match(
            onOk: InitiatedAuthenticationResult.Ok,
            onErr: error => MapOnError(error, canSelfResetMfa)
        );

    private static bool IsMfaChallenge(IdentityAuthenticationResult result) =>
        result.Match(
            onOk: _ => false,
            onErr: error =>
                error
                    is IdentityAuthenticationError.Challenge
                    {
                        ChallengeType: UkpsChallengeType.MultiFactorAuthenticationRequired
                            or UkpsChallengeType.SmsMultiFactorAuthenticationRequired,
                    }
        );

    private static InitiatedAuthenticationResult MapOnError(
        IdentityAuthenticationError error,
        bool canSelfResetMfa
    )
    {
        return InitiatedAuthenticationResult.Err(
            error.Match<InitiateAuthenticationError>(
                unauthorised: () => new InitiateAuthenticationError.Unauthorised(),
                challenge: c => new InitiateAuthenticationError.Challenge
                {
                    ChallengeType = c.ChallengeType,
                    AuthenticationSession = c.AuthenticationSession,
                    AlternativeMfaMethods = GetAlternativeActions(c, canSelfResetMfa),
                }
            )
        );
    }

    private static AuthenticationAction[]? GetAlternativeActions(
        IdentityAuthenticationError.Challenge challenge,
        bool canSelfResetMfa
    )
    {
        AuthenticationAction[]? switchActions = challenge
            .AlternativeMfaMethods?.Select(AuthenticationAction.FromMfaMethod)
            .ToArray();

        return canSelfResetMfa
            ? [.. switchActions ?? [], new AuthenticationAction.AccountRecoveryResetMfaAction()]
            : switchActions;
    }
}
