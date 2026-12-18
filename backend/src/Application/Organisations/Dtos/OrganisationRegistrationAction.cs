namespace UKPS.Api.Application.Organisations.Dtos;

/// <summary>
/// Something an approval body may do with a registration request. Viewing is implied by the
/// request being returned.
/// </summary>
public enum OrganisationRegistrationAction
{
    /// <summary>Approve a requested registration, which sends the agreement.</summary>
    Approve = 0,

    /// <summary>Reject a requested registration.</summary>
    Reject = 1,

    /// <summary>
    /// Change the organisation's scope to one of the scope change options. On a rejected
    /// registration this also approves it.
    /// </summary>
    ChangeScope = 2,

    /// <summary>Approve a rejected registration.</summary>
    OverturnRejection = 3,

    /// <summary>Take away an active organisation's access.</summary>
    RevokeAccess = 4,

    /// <summary>Give a removed organisation its access back.</summary>
    RestoreAccess = 5,
}
