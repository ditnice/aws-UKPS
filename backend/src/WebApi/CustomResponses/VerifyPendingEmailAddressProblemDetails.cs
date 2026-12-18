using Microsoft.AspNetCore.Mvc;

namespace UKPS.Api.WebApi.CustomResponses;

/// <summary>
/// Problem details returned when verifying a pending email address fails.
/// </summary>
public sealed class VerifyPendingEmailAddressProblemDetails : ProblemDetails
{
    /// <summary>
    /// The code identifying why verification failed.
    /// </summary>
    public required VerifyPendingEmailAddressErrorCode Code { get; init; }

    /// <summary>The user does not exist.</summary>
    /// <param name="userId">The ID of the user that was not found.</param>
    /// <returns>A 404 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails UserNotFound(int userId) =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.UserNotFound,
            Status = StatusCodes.Status404NotFound,
            Title = "User not found",
            Detail = $"No user with ID {userId} exists.",
        };

    /// <summary>The caller may not verify the email address for this user.</summary>
    /// <returns>A 403 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails Unauthorised() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.Unauthorised,
            Status = StatusCodes.Status403Forbidden,
            Title = "Unauthorised",
            Detail = "You are not authorised to verify the email address for this user.",
        };

    /// <summary>The user has no pending email address awaiting verification.</summary>
    /// <returns>A 409 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails NoPendingEmail() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.NoPendingEmail,
            Status = StatusCodes.Status409Conflict,
            Title = "No pending email",
            Detail = "This user has no pending email address awaiting verification.",
        };

    /// <summary>The pending email address has already been verified.</summary>
    /// <returns>A 409 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails EmailAlreadyVerified() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.EmailAlreadyVerified,
            Status = StatusCodes.Status409Conflict,
            Title = "Email already verified",
            Detail = "The pending email address has already been verified.",
        };

    /// <summary>The verification token is invalid or has expired.</summary>
    /// <returns>A 400 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails InvalidVerificationToken() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.InvalidVerificationToken,
            Status = StatusCodes.Status400BadRequest,
            Title = "Invalid verification token",
            Detail = "The verification token provided is invalid or has expired.",
        };

    /// <summary>A concurrent change to the user was detected.</summary>
    /// <returns>A 409 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails ConcurrentChangeDetected() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.ConcurrentChangeDetected,
            Status = StatusCodes.Status409Conflict,
            Title = "Email address change could not be completed",
            Detail =
                "A concurrent change was detected. Please try changing your email address again through the portal.",
        };

    /// <summary>The pending email address has expired.</summary>
    /// <returns>A 410 problem.</returns>
    public static VerifyPendingEmailAddressProblemDetails PendingEmailExpired() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.PendingEmailExpired,
            Status = StatusCodes.Status410Gone,
            Title = "Pending email expired",
            Detail =
                "The pending email address has expired. Please request the email address change again.",
        };
}
