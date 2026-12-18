namespace UKPS.Api.WebApi.CustomResponses;

/// <summary>
/// The reasons verifying a pending email address can fail.
/// </summary>
public enum VerifyPendingEmailAddressErrorCode
{
    /// <summary>The user does not exist.</summary>
    UserNotFound = 0,

    /// <summary>The user has no pending email address awaiting verification.</summary>
    NoPendingEmail = 1,

    /// <summary>The pending email address has already been verified.</summary>
    EmailAlreadyVerified = 2,

    /// <summary>The verification token is invalid or has expired.</summary>
    InvalidVerificationToken = 3,

    /// <summary>A concurrent change to the user was detected.</summary>
    ConcurrentChangeDetected = 4,

    /// <summary>The pending email address has expired.</summary>
    PendingEmailExpired = 5,
}
