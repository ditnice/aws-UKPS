using System.Globalization;
using System.Security.Claims;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.WebApi.InternalServices.Identity;

internal class WebApiCurrentUserInfoService : ICurrentUserInfoService
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    private ClaimsPrincipal Principal =>
        _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal();

    public WebApiCurrentUserInfoService(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public CurrentUser GetCurrentUserInfo()
    {
        return ParseFromUserPrincipal(Principal);
    }

    public CognitoUsername GetCurrentCognitoUsername()
    {
        return FindCognitoUsername(Principal);
    }

    public CognitoSessionId? GetCurrentSessionId() => FindSessionIdOrDefault(Principal);

    public DateTime? GetCurrentSessionAuthenticatedAt() =>
        long.TryParse(
            Principal.FindFirstValue("auth_time"),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out long authTime
        )
            ? DateTimeOffset.FromUnixTimeSeconds(authTime).UtcDateTime
            : null;

    private static string FindUserEmail(ClaimsPrincipal claimsPrincipal)
    {
        string? userEmailClaim = claimsPrincipal.FindFirstValue(UkpsClaimTypes.Email);
        return userEmailClaim
            ?? throw new InvalidOperationException($"Invalid {UkpsClaimTypes.Email} claim value.");
    }

    private static CognitoSessionId? FindSessionIdOrDefault(ClaimsPrincipal claimsPrincipal) =>
        claimsPrincipal.FindFirstValue(UkpsClaimTypes.SessionId) is { } sessionId
            ? CognitoSessionId.Parse(sessionId)
            : null;

    private static CognitoSessionId FindSessionId(ClaimsPrincipal claimsPrincipal) =>
        FindSessionIdOrDefault(claimsPrincipal)
        ?? throw new InvalidOperationException($"Invalid {UkpsClaimTypes.SessionId} claim value.");

    private static int FindOrganisationId(ClaimsPrincipal claimsPrincipal)
    {
        string? organisationIdClaim = claimsPrincipal.FindFirstValue(UkpsClaimTypes.OrganisationId);
        return int.TryParse(organisationIdClaim, CultureInfo.InvariantCulture, out var orgId)
            ? orgId
            : throw new InvalidOperationException(
                $"Invalid {UkpsClaimTypes.OrganisationId} claim value."
            );
    }

    private static UserRole FindUserRole(ClaimsPrincipal claimsPrincipal)
    {
        string? userRoleClaim = claimsPrincipal.FindFirstValue(UkpsClaimTypes.UserRole);
        return Enum.TryParse<UserRole>(userRoleClaim, out var role) && Enum.IsDefined(role)
            ? role
            : throw new InvalidOperationException(
                $"Invalid {UkpsClaimTypes.UserRole} claim value."
            );
    }

    private static OrganisationType FindOrganisationType(ClaimsPrincipal claimsPrincipal)
    {
        string? organisationTypeClaim = claimsPrincipal.FindFirstValue(
            UkpsClaimTypes.OrganisationType
        );
        return
            Enum.TryParse<OrganisationType>(organisationTypeClaim, out var organisationType)
            && Enum.IsDefined(organisationType)
            ? organisationType
            : throw new InvalidOperationException(
                $"Invalid {UkpsClaimTypes.OrganisationType} claim value."
            );
    }

    private static int[] FindSelectableOrganisationIds(ClaimsPrincipal claimsPrincipal)
    {
        return claimsPrincipal
            .FindAll(UkpsClaimTypes.SelectableOrganisationId)
            .Select(claim =>
                int.TryParse(claim.Value, CultureInfo.InvariantCulture, out var organisationId)
                    ? organisationId
                    : throw new InvalidOperationException(
                        $"Invalid {UkpsClaimTypes.SelectableOrganisationId} claim value."
                    )
            )
            .ToArray();
    }

    private static CognitoUsername FindCognitoUsername(ClaimsPrincipal claimsPrincipal)
    {
        string usernameValue =
            claimsPrincipal.FindFirstValue(UkpsClaimTypes.Username)
            ?? throw new InvalidOperationException(
                $"Invalid {UkpsClaimTypes.Username} claim value."
            );
        return CognitoUsername.Parse(usernameValue);
    }

    public static CurrentUser ParseFromUserPrincipal(ClaimsPrincipal claimsPrincipal)
    {
        return new CurrentUser
        {
            OrganisationId = FindOrganisationId(claimsPrincipal),
            UserRole = FindUserRole(claimsPrincipal),
            OrganisationType = FindOrganisationType(claimsPrincipal),
            Email = FindUserEmail(claimsPrincipal),
            CognitoUsername = FindCognitoUsername(claimsPrincipal),
            CurrentSessionId = FindSessionId(claimsPrincipal),
            SelectableOrganisationIds = FindSelectableOrganisationIds(claimsPrincipal),
            ApprovalBody = FindApprovalBody(claimsPrincipal),
        };
    }

    private static ApprovalBody? FindApprovalBody(ClaimsPrincipal claimsPrincipal)
    {
        string? approvalBodyClaim = claimsPrincipal.FindFirstValue(UkpsClaimTypes.ApprovalBody);
        if (approvalBodyClaim is null)
        {
            return null;
        }
        return
            Enum.TryParse<ApprovalBody>(approvalBodyClaim, out var approvalBody)
            && Enum.IsDefined(approvalBody)
            ? approvalBody
            : throw new InvalidOperationException(
                $"Invalid {UkpsClaimTypes.ApprovalBody} claim value."
            );
    }
}
