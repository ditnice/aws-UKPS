namespace UKPS.Api.Application.Users.Errors;

/// <summary>
/// Represents errors that can occur when resending a user's onboarding email.
/// </summary>
public abstract record ResendOnboardingEmailError
{
    /// <summary>
    /// Prevents direct instantiation of resend errors.
    /// </summary>
    protected ResendOnboardingEmailError() { }

    /// <summary>
    /// The current user is not permitted to resend onboarding emails for the organisation.
    /// </summary>
    public sealed record NotAllowed : ResendOnboardingEmailError;

    /// <summary>
    /// The user does not exist or is not a member of the organisation.
    /// </summary>
    public sealed record UserNotFound : ResendOnboardingEmailError;

    /// <summary>
    /// The user has already set up their account, or is part way through doing so.
    /// </summary>
    public sealed record SetupNotPending : ResendOnboardingEmailError;

    /// <summary>
    /// This request did not send an email, because sending failed or another resend happened at the
    /// same time. The previous setup link no longer works, so the resend should be retried.
    /// </summary>
    public sealed record EmailNotSent : ResendOnboardingEmailError;

    internal TResult Match<TResult>(
        Func<NotAllowed, TResult> notAllowed,
        Func<UserNotFound, TResult> userNotFound,
        Func<SetupNotPending, TResult> setupNotPending,
        Func<EmailNotSent, TResult> emailNotSent
    ) =>
        this switch
        {
            NotAllowed e => notAllowed(e),
            UserNotFound e => userNotFound(e),
            SetupNotPending e => setupNotPending(e),
            EmailNotSent e => emailNotSent(e),
            _ => throw new InvalidOperationException(
                $"Unknown {nameof(ResendOnboardingEmailError)} type: {GetType().Name}."
            ),
        };
}
