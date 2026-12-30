using System.Diagnostics;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;

namespace UKPS.Api.Application.InternalServices.Identity;

internal abstract record IdentityAuthenticationError
{
    public sealed record Unauthorised : IdentityAuthenticationError;

    public sealed record Challenge : IdentityAuthenticationError
    {
        public required UkpsChallengeType ChallengeType { get; init; }

        public required string AuthenticationSession { get; init; }

        public IReadOnlyList<MfaMethod>? AlternativeMfaMethods { get; init; }
    }

    internal TResult Match<TResult>(
        Func<TResult> unauthorised,
        Func<Challenge, TResult> challenge
    ) =>
        this switch
        {
            Unauthorised => unauthorised(),
            Challenge c => challenge(c),
            _ => throw new UnreachableException(),
        };
}
