namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Represents the types of events that can occur in the IAM (Identity and Access Management) system.
/// </summary>
public enum IamEventType
{
    /// <summary>
    /// Indicates that a field has been updated.
    /// </summary>
    FieldUpdated = 0,

    /// <summary>
    /// Indicates that the status has changed.
    /// </summary>
    StatusChanged = 1,

    /// <summary>
    /// Indicates that the role has changed.
    /// </summary>
    RoleChanged = 2,

    /// <summary>
    /// Indicates that the entity has been enabled.
    /// </summary>
    Enabled = 3,

    /// <summary>
    /// Indicates that the entity has been disabled.
    /// </summary>
    Disabled = 4,

    /// <summary>
    /// Indicates that the entity has been created.
    /// </summary>
    Created = 5,

    /// <summary>
    /// Indicates that the entity has been deleted.
    /// </summary>
    Deleted = 6,

    /// <summary>
    /// Indicates that additional information has been requested.
    /// </summary>
    InformationRequested = 7,

    /// <summary>
    /// Indicates that terms have been requested.
    /// </summary>
    TermsRequested = 8,

    /// <summary>
    /// Indicates that terms have been signed.
    /// </summary>
    TermsSigned = 9,

    /// <summary>
    /// Indicates that terms have expired.
    /// </summary>
    TermsExpired = 10,

    /// <summary>
    /// Indicates that the user's multi-factor authentication method has been set or updated.
    /// </summary>
    MfaUpdated = 11,

    // Approval body actions on an organisation. Each row's field path and values say what
    // changed: the organisation's status, or for ScopeChanged its registration type.

    /// <summary>A registration was approved by the body that manages it.</summary>
    RegistrationApproved = 12,

    /// <summary>A registration was rejected by the body that manages it.</summary>
    RegistrationRejected = 13,

    /// <summary>NICE approved a rejected registration.</summary>
    RejectionOverturned = 14,

    /// <summary>
    /// The organisation's scope was changed. On a rejected registration a
    /// <see cref="RegistrationApproved"/> row follows, as the change approves it.
    /// </summary>
    ScopeChanged = 15,

    /// <summary>NICE revoked an active organisation's access.</summary>
    AccessRevoked = 16,

    /// <summary>NICE restored a removed organisation's access.</summary>
    AccessRestored = 17,

    /// <summary>
    /// Another organisation with the same name was approved, so this organisation's latest
    /// registration was superseded and the organisation rejected.
    /// </summary>
    RegistrationSuperseded = 18,

    /// <summary>
    /// The user's multi-factor authentication was reset, by themselves or an admin, so they must set it up again.
    /// </summary>
    MfaReset = 19,
}
