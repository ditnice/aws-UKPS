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

    internal static VerifyPendingEmailAddressProblemDetails UserNotFound(int userId) =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.UserNotFound,
            Status = StatusCodes.Status404NotFound,
            Title = "User not found",
            Detail = $"No user with ID {userId} exists.",
        };

    internal static VerifyPendingEmailAddressProblemDetails NoPendingEmail() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.NoPendingEmail,
            Status = StatusCodes.Status409Conflict,
            Title = "No pending email",
            Detail = "This user has no pending email address awaiting verification.",
        };

    internal static VerifyPendingEmailAddressProblemDetails EmailAlreadyVerified() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.EmailAlreadyVerified,
            Status = StatusCodes.Status409Conflict,
            Title = "Email already verified",
            Detail = "The pending email address has already been verified.",
        };

    internal static VerifyPendingEmailAddressProblemDetails InvalidVerificationToken() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.InvalidVerificationToken,
            Status = StatusCodes.Status400BadRequest,
            Title = "Invalid verification token",
            Detail = "The verification token provided is invalid or has expired.",
        };

    internal static VerifyPendingEmailAddressProblemDetails ConcurrentChangeDetected() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.ConcurrentChangeDetected,
            Status = StatusCodes.Status409Conflict,
            Title = "Email address change could not be completed",
            Detail =
                "A concurrent change was detected. Please try changing your email address again through the portal.",
        };

    internal static VerifyPendingEmailAddressProblemDetails PendingEmailExpired() =>
        new()
        {
            Code = VerifyPendingEmailAddressErrorCode.PendingEmailExpired,
            Status = StatusCodes.Status410Gone,
            Title = "Pending email expired",
            Detail =
                "The pending email address has expired. Please request the email address change again.",
        };
}
