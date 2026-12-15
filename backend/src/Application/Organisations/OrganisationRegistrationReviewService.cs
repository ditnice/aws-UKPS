using System.Diagnostics;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Enums;
using RegistrationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationReviewDto,
    UKPS.Api.Application.Organisations.Errors.GetOrganisationRegistrationError
>;
using RegistrationsResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationListItemDto>,
    UKPS.Api.Application.Organisations.Errors.GetOrganisationRegistrationsError
>;
using ScopesResult = UKPS.Api.Application.Common.Result<
    System.Collections.Generic.IReadOnlyCollection<UKPS.Api.Application.Organisations.Dtos.OrganisationRegistrationType>,
    UKPS.Api.Application.Organisations.Errors.GetOrganisationRegistrationsError
>;

namespace UKPS.Api.Application.Organisations;

// Each request is seen as it stands for its organisation:
// - The latest request (any status but superseded; an organisation has only one) has the
//   organisation's current scope and status, and can be acted on (GetPermittedActions).
// - A superseded request keeps the scope it was rejected under, is rejected, and is frozen.
// A body sees a request when it can see that scope (RegistrationReviewPolicy.CanView).
internal sealed class OrganisationRegistrationReviewService(
    AppDbContext dbContext,
    ICurrentUserInfoService currentUserInfoService
) : IOrganisationRegistrationReviewService
{
    private static readonly (
        RegistrationReviewAction Permitted,
        OrganisationRegistrationAction Action
    )[] _actions =
    [
        (RegistrationReviewAction.Approve, OrganisationRegistrationAction.Approve),
        (RegistrationReviewAction.Reject, OrganisationRegistrationAction.Reject),
        (RegistrationReviewAction.ChangeScope, OrganisationRegistrationAction.ChangeScope),
        (RegistrationReviewAction.Overturn, OrganisationRegistrationAction.Overturn),
        (RegistrationReviewAction.RevokeAccess, OrganisationRegistrationAction.RevokeAccess),
        (RegistrationReviewAction.RestoreAccess, OrganisationRegistrationAction.RestoreAccess),
    ];

    public async Task<RegistrationsResult> GetOrganisationRegistrations(
        GetOrganisationRegistrationsQueryDto query,
        CancellationToken cancellationToken
    )
    {
        if (currentUserInfoService.GetCurrentUserInfo().ApprovalBody is not { } body)
        {
            return RegistrationsResult.Err(new GetOrganisationRegistrationsError.NotAllowed());
        }

        IQueryable<RequestRow> rows = ApplyFilters(GetVisibleRows(body), query);

        int totalCount = await rows.CountAsync(cancellationToken);

        List<RequestRow> page = await Sort(rows, query.SortBy, query.SortDirection)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return RegistrationsResult.Ok(
            new PaginatedResponseDto<OrganisationRegistrationListItemDto>
            {
                Items = [.. page.Select(row => ToListItem(row, body))],
                TotalCount = totalCount,
                Page = query.Page,
                PageSize = query.PageSize,
            }
        );
    }

    public ScopesResult GetVisibleScopes() =>
        currentUserInfoService.GetCurrentUserInfo().ApprovalBody is { } body
            ? ScopesResult.Ok([.. RegistrationReviewPolicy.GetVisibleTypes(body).Order()])
            : ScopesResult.Err(new GetOrganisationRegistrationsError.NotAllowed());

    public async Task<RegistrationResult> GetOrganisationRegistration(
        int id,
        CancellationToken cancellationToken
    )
    {
        if (currentUserInfoService.GetCurrentUserInfo().ApprovalBody is not { } body)
        {
            return RegistrationResult.Err(new GetOrganisationRegistrationError.NotAllowed());
        }

        RequestRow? row = await GetVisibleRows(body)
            .SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

        if (row is null)
        {
            return RegistrationResult.Err(new GetOrganisationRegistrationError.NotFound());
        }

        OrganisationRegistrationType scope = GetScope(row);
        RegistrationReviewAction permitted = GetPermittedActions(row, scope, body);

        return RegistrationResult.Ok(
            new OrganisationRegistrationReviewDto
            {
                OrganisationName = row.OrganisationName,
                Scope = scope,
                PermittedActions =
                [
                    .. _actions.Where(a => permitted.HasFlag(a.Permitted)).Select(a => a.Action),
                ],
                ScopeChangeOptions = row.IsLatest
                    ?
                    [
                        .. Enum.GetValues<OrganisationRegistrationType>()
                            .Where(to =>
                                RegistrationReviewPolicy.CanChangeScope(
                                    body,
                                    scope,
                                    row.Status,
                                    to,
                                    null
                                )
                            ),
                    ]
                    : [],
            }
        );
    }

    private sealed record RequestRow
    {
        public int Id { get; init; }
        public required string ChampionFullName { get; init; }
        public required string ChampionEmail { get; init; }
        public required string OrganisationName { get; init; }
        public bool IsLatest { get; init; }
        public OrganisationType OrganisationType { get; init; }
        public PharmaceuticalEntity AllowedPharmaceuticalEntity { get; init; }
        public UserOrgStatus Status { get; init; }
        public DateTime SubmittedAt { get; init; }
    }

    private IQueryable<RequestRow> GetVisibleRows(ApprovalBody body) =>
        WhereScopeIn(
            dbContext
                .OrganisationRegistrationRequests.Where(r => r.Organisation!.ApprovalBody == null)
                .Select(r => new RequestRow
                {
                    Id = r.Id,
                    ChampionFullName = r.ChampionFullName,
                    ChampionEmail = r.ChampionEmail,
                    OrganisationName = r.Organisation!.OrganisationName,
                    IsLatest = r.Status != RegistrationRequestStatus.Superseded,
                    OrganisationType =
                        r.Status == RegistrationRequestStatus.Superseded
                            ? r.OrganisationType
                            : r.Organisation.OrganisationType,
                    AllowedPharmaceuticalEntity =
                        r.Status == RegistrationRequestStatus.Superseded
                            ? r.AllowedPharmaceuticalEntity
                            : r.Organisation.AllowedPharmaceuticalEntity,
                    Status =
                        r.Status == RegistrationRequestStatus.Superseded
                            ? UserOrgStatus.Rejected
                            : r.Organisation.Status,
                    SubmittedAt = r.CreatedAt,
                }),
            RegistrationReviewPolicy.GetVisibleTypes(body)
        );

    // Pharma companies are matched on their entities; horizon scanning and strategic
    // organisations on their type alone, as OrganisationRegistrationTypeMapping.FromOrganisation
    // maps them. OrganisationRegistrationReviewServiceTests checks this against CanView.
    private static IQueryable<RequestRow> WhereScopeIn(
        IQueryable<RequestRow> rows,
        IEnumerable<OrganisationRegistrationType> scopes
    )
    {
        (OrganisationType Type, PharmaceuticalEntity Entity)[] stored =
        [
            .. scopes.Select(OrganisationRegistrationTypeMapping.ToOrganisation),
        ];
        PharmaceuticalEntity[] pharmaEntities =
        [
            .. stored.Where(v => v.Type == OrganisationType.PharmaCompany).Select(v => v.Entity),
        ];
        OrganisationType[] otherTypes =
        [
            .. stored
                .Where(v => v.Type != OrganisationType.PharmaCompany)
                .Select(v => v.Type)
                .Distinct(),
        ];

        return rows.Where(r =>
            (
                r.OrganisationType == OrganisationType.PharmaCompany
                && pharmaEntities.Contains(r.AllowedPharmaceuticalEntity)
            ) || otherTypes.Contains(r.OrganisationType)
        );
    }

    private static IQueryable<RequestRow> ApplyFilters(
        IQueryable<RequestRow> rows,
        GetOrganisationRegistrationsQueryDto query
    )
    {
        if (query.Status.Count > 0)
        {
            rows = rows.Where(r => query.Status.Contains(r.Status));
        }

        if (query.Scope.Count > 0)
        {
            rows = WhereScopeIn(rows, query.Scope);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string pattern = $"%{Helpers.EscapeLikePattern(query.Search.Trim())}%";
            rows = rows.Where(r =>
                EF.Functions.ILike(r.OrganisationName, pattern, "\\")
                || EF.Functions.ILike(r.ChampionFullName, pattern, "\\")
            );
        }

        return rows;
    }

    private static IQueryable<RequestRow> Sort(
        IQueryable<RequestRow> rows,
        GetOrganisationRegistrationsSortValue sortBy,
        SortDirection sortDirection
    )
    {
        IOrderedQueryable<RequestRow> ordered = sortBy switch
        {
            GetOrganisationRegistrationsSortValue.SubmittedAt => OrderBy(
                rows,
                r => r.SubmittedAt,
                sortDirection
            ),
            GetOrganisationRegistrationsSortValue.OrganisationName => OrderBy(
                rows,
                r => r.OrganisationName,
                sortDirection
            ),
            GetOrganisationRegistrationsSortValue.ChampionEmail => OrderBy(
                rows,
                r => r.ChampionEmail,
                sortDirection
            ),
            GetOrganisationRegistrationsSortValue.ChampionFullName => OrderBy(
                rows,
                r => r.ChampionFullName,
                sortDirection
            ),
            GetOrganisationRegistrationsSortValue.Status => OrderBy(
                rows,
                r =>
                    r.Status == UserOrgStatus.Active ? 0 // Active
                    : r.Status == UserOrgStatus.ApprovedPendingSignature ? 1 // Approved, pending signature
                    : r.Status == UserOrgStatus.Rejected ? 2 // Rejected
                    : r.Status == UserOrgStatus.Removed ? 3 // Removed
                    : r.Status == UserOrgStatus.RequestedAccess ? 4 // Requested
                    : 5, // Signed, awaiting setup
                sortDirection
            ),
            GetOrganisationRegistrationsSortValue.OrganisationType => OrderBy(
                rows,
                r =>
                    r.OrganisationType == OrganisationType.HorizonScanning ? 0
                    : r.OrganisationType == OrganisationType.Strategic ? 1
                    : r.AllowedPharmaceuticalEntity == PharmaceuticalEntity.Vaccines ? 2
                    : r.AllowedPharmaceuticalEntity == PharmaceuticalEntity.Medicines ? 3
                    : 4, // Medicines and vaccines
                sortDirection
            ),
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortBy),
                $"Unexpected value: {sortBy}"
            ),
        };

        return sortDirection == SortDirection.Ascending
            ? ordered.ThenBy(r => r.Id)
            : ordered.ThenByDescending(r => r.Id);
    }

    private static IOrderedQueryable<RequestRow> OrderBy<TKey>(
        IQueryable<RequestRow> rows,
        Expression<Func<RequestRow, TKey>> key,
        SortDirection sortDirection
    ) =>
        sortDirection switch
        {
            SortDirection.Ascending => rows.OrderBy(key),
            SortDirection.Descending => rows.OrderByDescending(key),
            _ => throw new ArgumentOutOfRangeException(
                nameof(sortDirection),
                $"Unexpected value: {sortDirection}"
            ),
        };

    private static OrganisationRegistrationListItemDto ToListItem(RequestRow row, ApprovalBody body)
    {
        OrganisationRegistrationType scope = GetScope(row);

        return new OrganisationRegistrationListItemDto
        {
            Id = row.Id,
            ChampionFullName = row.ChampionFullName,
            ChampionEmail = row.ChampionEmail,
            OrganisationName = row.OrganisationName,
            Scope = scope,
            Status = row.Status,
            SubmittedAt = row.SubmittedAt,
            CanManage = GetPermittedActions(row, scope, body) != RegistrationReviewAction.None,
        };
    }

    // Anything beyond viewing. Frozen requests allow nothing, and approval body organisations
    // are filtered out of the rows.
    private static RegistrationReviewAction GetPermittedActions(
        RequestRow row,
        OrganisationRegistrationType scope,
        ApprovalBody body
    ) =>
        row.IsLatest
            ? RegistrationReviewPolicy.GetPermittedActions(body, scope, row.Status, null)
                & ~RegistrationReviewAction.View
            : RegistrationReviewAction.None;

    // Every visible row has a registration type: the filter only matches mapped ones.
    private static OrganisationRegistrationType GetScope(RequestRow row) =>
        OrganisationRegistrationTypeMapping.FromOrganisation(
            row.OrganisationType,
            row.AllowedPharmaceuticalEntity
        ) ?? throw new UnreachableException("A visible request always has a registration type.");
}
