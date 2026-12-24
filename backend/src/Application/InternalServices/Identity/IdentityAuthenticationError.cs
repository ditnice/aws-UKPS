using System.Diagnostics;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;

namespace UKPS.Api.Application.InternalServices.Identity;

internal abstract record IdentityAuthenticationError
{
    public sealed record Unauthorised : IdentityAuthenticationError;

    public sealed record VerificationRequired : IdentityAuthenticationError;

    public sealed record PendingEmailExpired : IdentityAuthenticationError;

    public sealed record Challenge : IdentityAuthenticationError
    {
        public required UkpsChallengeType ChallengeType { get; init; }

        public required string AuthenticationSession { get; init; }

        public Uri? OtpAuthUri { get; init; }

        public IReadOnlyList<MfaMethod>? AlternativeMfaMethods { get; init; }
    }

    internal TResult Match<TResult>(
        Func<TResult> unauthorised,
        Func<TResult> verificationRequired,
        Func<Challenge, TResult> challenge,
        Func<TResult> pendingEmailExpired
    ) =>
        this switch
        {
            Unauthorised => unauthorised(),
            VerificationRequired => verificationRequired(),
            Challenge c => challenge(c),
            PendingEmailExpired => pendingEmailExpired(),
            _ => throw new UnreachableException(),
        };
}
