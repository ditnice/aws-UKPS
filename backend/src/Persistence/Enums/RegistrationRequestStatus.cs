namespace UKPS.Api.Persistence.Enums;

/// <summary>
/// Where an organisation registration request is. Kept in step with its approved and rejected
/// columns by a check constraint.
/// </summary>
public enum RegistrationRequestStatus
{
    /// <summary>Awaiting a decision.</summary>
    Pending = 0,

    /// <summary>Approved, including a rejection that NICE has overturned.</summary>
    Approved = 1,

    /// <summary>Rejected, and the latest request of its organisation.</summary>
    Rejected = 2,

    /// <summary>
    /// Rejected, then the organisation registered again. Frozen: still visible, but nobody can
    /// act on it.
    /// </summary>
    Superseded = 3,
}
