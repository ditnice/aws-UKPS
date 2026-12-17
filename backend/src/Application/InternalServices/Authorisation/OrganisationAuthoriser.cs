using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.InternalServices.Authorisation;

internal class OrganisationAuthoriser : IOrganisationAuthoriser
{
    private readonly ICurrentUserInfoService _currentUserInfoService;
    private static readonly Operation[] _allowedOperationsForStandardUser =
    [
        Operation.Read,
        Operation.CreateRecord,
        Operation.EditRecordContent,
        Operation.ChangeRecordStatus,
        Operation.DiscardRecord,
        Operation.ConfirmRecord,
    ];

    // Operations that create, discard or confirm records, or change their content or status. Super
    // users (who can otherwise act on every organisation) and horizon scanners (who only read
    // records) are denied all of them.
    private static readonly Operation[] _recordWriteOperations =
    [
        Operation.CreateRecord,
        Operation.EditRecordContent,
        Operation.ChangeRecordStatus,
        Operation.DiscardRecord,
        Operation.ConfirmRecord,
    ];

    public OrganisationAuthoriser(ICurrentUserInfoService currentUserInfoService)
    {
        _currentUserInfoService = currentUserInfoService;
    }

    public ValueOrAll<int> GetAuthorisedOrganisations(Operation operation)
    {
        var currentUser = _currentUserInfoService.GetCurrentUserInfo();
        bool isHorizonScanner = currentUser.OrganisationType == OrganisationType.HorizonScanning;

        // Only horizon scanners can view every organisation's records and manage a watchlist.
        // Return early so no role (Champion gets everything for its own organisation)
        // can reach this operation.
        if (operation == Operation.ViewAllRecords || operation == Operation.ManageWatchlist)
        {
            return isHorizonScanner ? ValueOrAll<int>.All : ValueOrAll<int>.None();
        }

        // Horizon scanners read records but never write them.
        if (isHorizonScanner && _recordWriteOperations.Contains(operation))
        {
            return ValueOrAll<int>.None();
        }

        return currentUser.UserRole switch
        {
            UserRole.Super when _recordWriteOperations.Contains(operation) =>
                ValueOrAll<int>.None(),
            UserRole.Super => ValueOrAll<int>.All,
            UserRole.Champion => currentUser.OrganisationId,
            UserRole.Standard when _allowedOperationsForStandardUser.Contains(operation) =>
                currentUser.OrganisationId,
            _ => ValueOrAll<int>.None(),
        };
    }
}
