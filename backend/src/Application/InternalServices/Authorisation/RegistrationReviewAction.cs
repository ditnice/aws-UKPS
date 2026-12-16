namespace UKPS.Api.Application.InternalServices.Authorisation;

/// <summary>
/// What an approval body may do with an organisation that registered, and its latest
/// registration request.
/// </summary>
[Flags]
internal enum RegistrationReviewAction
{
    None = 0,

    /// <summary>See the organisation, its status and its registration requests.</summary>
    View = 1,

    /// <summary>Approve a requested registration, which sends the agreement.</summary>
    Approve = 2,

    /// <summary>Reject a requested registration.</summary>
    Reject = 4,

    /// <summary>
    /// Change the organisation type and entities. On a requested registration this moves it to
    /// the body that manages the new scope. On a rejected one it approves it. Scope changes are
    /// restricted once an organisation is active, with medicines and vaccine-only types only able to
    /// expand to both medicines and vaccines, and strategic reporting organisation only able to expand to horizon scanning.
    /// </summary>
    ChangeScope = 8,

    /// <summary>
    /// Approve a rejected registration. Approvals are never overturned (although access
    /// can be revoked by NICE once active).
    /// </summary>
    OverturnRejection = 16,

    /// <summary>Take away an active organisation's access, moving it to removed.</summary>
    RevokeAccess = 32,

    /// <summary>Give a removed organisation its access back, moving it to active.</summary>
    RestoreAccess = 64,
}
