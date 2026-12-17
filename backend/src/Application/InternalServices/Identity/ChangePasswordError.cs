namespace UKPS.Api.Application.InternalServices.Identity;

/// <summary>
/// Represents the ways in which an authenticated user's password change can fail.
/// </summary>
/// <remarks>
/// This is a closed set of cases. Use <see cref="Match{TResult}"/> to handle every
/// case exhaustively.
/// </remarks>
public abstract record ChangePasswordError
{
    /// <summary>
    /// The current password supplied is incorrect.
    /// </summary>
    public sealed record IncorrectCurrentPassword : ChangePasswordError;

    /// <summary>
    /// The new password does not satisfy the password policy
    /// (for example length or required character classes).
    /// </summary>
    public sealed record InvalidPassword : ChangePasswordError;

    /// <summary>
    /// The new password matches a previously used password.
    /// </summary>
    public sealed record HistoryPolicyViolation : ChangePasswordError;

    /// <summary>
    /// Too many requests were made in a short period and the request was throttled.
    /// </summary>
    public sealed record TooManyRequests : ChangePasswordError;

    /// <summary>
    /// The step-up token is missing, wrong, expired or already used, so the caller must
    /// re-authenticate. Nothing was changed.
    /// </summary>
    public sealed record ReauthenticationRequired : ChangePasswordError;

    internal TResult Match<TResult>(
        Func<IncorrectCurrentPassword, TResult> incorrectCurrentPassword,
        Func<InvalidPassword, TResult> invalidPassword,
        Func<HistoryPolicyViolation, TResult> historyPolicyViolation,
        Func<TooManyRequests, TResult> tooManyRequests,
        Func<ReauthenticationRequired, TResult> reauthenticationRequired
    ) =>
        this switch
        {
            IncorrectCurrentPassword e => incorrectCurrentPassword(e),
            InvalidPassword e => invalidPassword(e),
            HistoryPolicyViolation e => historyPolicyViolation(e),
            TooManyRequests e => tooManyRequests(e),
            ReauthenticationRequired e => reauthenticationRequired(e),
            _ => throw new InvalidOperationException(
                $"Unhandled {nameof(ChangePasswordError)} case: {GetType().Name}"
            ),
        };
}
