using UKPS.Api.Application.Common;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;

namespace UKPS.Api.Application.Users;

/// <summary>
/// Provides operations for managing user administration tasks.
/// </summary>
public interface IUserAdministrationService
{
    /// <summary>
    /// Onboards a new user into the system.
    /// </summary>
    /// <param name="command">
    /// The command containing the details of the user to onboard.
    /// </param>
    /// <param name="cancellationToken">
    /// A token used to cancel the asynchronous operation.
    /// </param>
    /// <returns>
    /// A result indicating whether the user was successfully onboarded or
    /// containing the reason the operation failed.
    /// </returns>
    Task<Result<int, OnboardUserError>> OnboardUser(
        OnboardUserCommandDto command,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Resends the onboarding email to a user who has not yet set up their account. A new setup
    /// link is issued, so any previously sent link stops working.
    /// </summary>
    /// <param name="command">The user and organisation the resend is for.</param>
    /// <param name="cancellationToken">
    /// A token used to cancel the asynchronous operation.
    /// </param>
    /// <returns>
    /// A result indicating whether the email was resent or the reason it was not.
    /// </returns>
    Task<Result<ResendOnboardingEmailError>> ResendOnboardingEmail(
        ResendOnboardingEmailCommandDto command,
        CancellationToken cancellationToken
    );
}
