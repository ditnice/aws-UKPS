using System.Security.Claims;
using Bogus;
using Microsoft.AspNetCore.Http;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.WebApi.InternalServices.Identity;

namespace UKPS.Api.Tests.WebApi.Utilities;

public class WebApiCurrentUserInfoServiceTests
{
    private readonly Claim[] _defaults =
    [
        new Claim(UkpsClaimTypes.OrganisationId, $"{0}"),
        new Claim(UkpsClaimTypes.UserRole, UserRole.Super.ToString()),
        new Claim(UkpsClaimTypes.OrganisationType, nameof(OrganisationType.Internal)),
        new Claim(UkpsClaimTypes.Email, "example.user@email.com"),
        new Claim(UkpsClaimTypes.Username, "24a97ae0-d7d2-4c6b-88de-d835b13e8038"),
        new Claim(UkpsClaimTypes.SessionId, "test-session"),
    ];

    [Fact]
    public void GetCurrentUserInfo_ShouldReturnCurrentUser_WhenClaimsAreValid()
    {
        Randomizer.Seed = new Random(0);
        var faker = new Faker();
        foreach (var userRole in Enum.GetValues<UserRole>())
        {
            var organisationId = faker.Random.Int(min: 0);
            var username = faker.Random.Guid().ToString();
            var service = CreateServiceWithOverrides(
                new Claim(UkpsClaimTypes.OrganisationId, $"{organisationId}"),
                new Claim(UkpsClaimTypes.UserRole, userRole.ToString()),
                new Claim(UkpsClaimTypes.Username, username)
            );

            CurrentUser result = service.GetCurrentUserInfo();

            result.OrganisationId.ShouldBe(organisationId);
            result.UserRole.ShouldBe(userRole);
            result.CognitoUsername.ShouldBe(CognitoUsername.Parse(username));
        }
    }

    [Theory]
    [InlineData(OrganisationType.PharmaCompany)]
    [InlineData(OrganisationType.HorizonScanning)]
    [InlineData(OrganisationType.Strategic)]
    [InlineData(OrganisationType.Internal)]
    public void GetCurrentUserInfo_ShouldReturnTheOrganisationTypeFromTheClaim(
        OrganisationType organisationType
    )
    {
        var service = CreateServiceWithOverrides(
            new Claim(UkpsClaimTypes.OrganisationType, organisationType.ToString())
        );

        CurrentUser result = service.GetCurrentUserInfo();

        result.OrganisationType.ShouldBe(organisationType);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("NotAnOrganisationType")]
    public void GetCurrentUserInfo_ShouldThrow_WhenOrganisationTypeClaimIsInvalid(string claimValue)
    {
        var service = CreateServiceWithOverrides(
            new Claim(UkpsClaimTypes.OrganisationType, claimValue)
        );

        var exception = Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());

        exception.Message.ShouldBe($"Invalid {UkpsClaimTypes.OrganisationType} claim value.");
    }

    [Theory]
    [InlineData(UkpsClaimTypes.OrganisationId)]
    [InlineData(UkpsClaimTypes.UserRole)]
    [InlineData(UkpsClaimTypes.OrganisationType)]
    [InlineData(UkpsClaimTypes.Email)]
    [InlineData(UkpsClaimTypes.Username)]
    [InlineData(UkpsClaimTypes.SessionId)]
    public void GetCurrentUserInfo_ShouldThrow_WhenExpectedClaimIsMissing(string missingClaimType)
    {
        var service = CreateServiceWithoutParams(missingClaimType);

        var exception = Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());

        exception.Message.ShouldBe($"Invalid {missingClaimType} claim value.");
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.5")]
    public void GetCurrentUserInfo_ShouldThrow_WhenOrganisationIdClaimIsInvalid(string claimValue)
    {
        var service = CreateServiceWithOverrides(
            new Claim(UkpsClaimTypes.OrganisationId, claimValue),
            new Claim(UkpsClaimTypes.UserRole, UserRole.Super.ToString())
        );

        var exception = Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());

        exception.Message.ShouldBe($"Invalid {UkpsClaimTypes.OrganisationId} claim value.");
    }

    [Theory]
    [InlineData("123")]
    public void GetCurrentUserInfo_ShouldThrow_WhenUserRoleClaimIsInvalid(string claimValue)
    {
        var service = CreateServiceWithOverrides(
            new Claim(UkpsClaimTypes.OrganisationId, "123"),
            new Claim(UkpsClaimTypes.UserRole, claimValue)
        );

        var exception = Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());

        exception.Message.ShouldBe($"Invalid {UkpsClaimTypes.UserRole} claim value.");
    }

    [Fact]
    public void GetCurrentUserInfo_ShouldReturnSessionIdFromOriginJtiClaim()
    {
        var service = CreateServiceWithOverrides(new Claim("origin_jti", "session-1"));

        service.GetCurrentUserInfo().CurrentSessionId.ShouldBe(CognitoSessionId.Parse("session-1"));
    }

    [Fact]
    public void GetCurrentUserInfo_ShouldReturnNoApprovalBody_WhenClaimIsMissing()
    {
        var service = CreateService(_defaults);

        service.GetCurrentUserInfo().ApprovalBody.ShouldBeNull();
    }

    [Theory]
    [InlineData(ApprovalBody.Nice)]
    [InlineData(ApprovalBody.Jcvi)]
    [InlineData(ApprovalBody.Abpi)]
    public void GetCurrentUserInfo_ShouldReturnApprovalBody_WhenClaimIsPresent(
        ApprovalBody approvalBody
    )
    {
        var service = CreateService([
            .. _defaults,
            new Claim(UkpsClaimTypes.ApprovalBody, approvalBody.ToString()),
        ]);

        service.GetCurrentUserInfo().ApprovalBody.ShouldBe(approvalBody);
    }

    [Theory]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("Mhra")]
    public void GetCurrentUserInfo_ShouldThrow_WhenApprovalBodyClaimIsInvalid(string claimValue)
    {
        var service = CreateService([
            .. _defaults,
            new Claim(UkpsClaimTypes.ApprovalBody, claimValue),
        ]);

        var exception = Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());

        exception.Message.ShouldBe($"Invalid {UkpsClaimTypes.ApprovalBody} claim value.");
    }

    [Fact]
    public void GetCurrentUserInfo_ShouldThrow_WhenHttpContextIsNull()
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns((HttpContext?)null);

        var service = new WebApiCurrentUserInfoService(accessor);

        Should.Throw<InvalidOperationException>(() => service.GetCurrentUserInfo());
    }

    [Fact]
    public void GetCurrentSessionId_ShouldReturnSessionId_WhenOnlyTheSessionClaimIsPresent()
    {
        var service = CreateService(new Claim(UkpsClaimTypes.SessionId, "session-1"));

        service.GetCurrentSessionId().ShouldBe(CognitoSessionId.Parse("session-1"));
    }

    [Fact]
    public void GetCurrentSessionId_ShouldReturnNull_WhenClaimMissing()
    {
        CreateService().GetCurrentSessionId().ShouldBeNull();
    }

    [Fact]
    public void GetCurrentSessionAuthenticatedAt_ShouldReturnAuthTime_WhenClaimIsValid()
    {
        var service = CreateService(new Claim("auth_time", "1796299200"));

        service
            .GetCurrentSessionAuthenticatedAt()
            .ShouldBe(new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("abc")]
    public void GetCurrentSessionAuthenticatedAt_ShouldReturnNull_WhenClaimMissingOrInvalid(
        string? claimValue
    )
    {
        var service = CreateService(claimValue is null ? [] : [new Claim("auth_time", claimValue)]);

        service.GetCurrentSessionAuthenticatedAt().ShouldBeNull();
    }

    private WebApiCurrentUserInfoService CreateServiceWithoutParams(
        params string[] claimTypesToRemove
    )
    {
        Claim[] claims = _defaults.Where(d => !claimTypesToRemove.Contains(d.Type)).ToArray();
        return CreateService(claims);
    }

    private WebApiCurrentUserInfoService CreateServiceWithOverrides(params Claim[] overrides)
    {
        Claim[] claims = _defaults
            .Select(d =>
                overrides.FirstOrDefault(o =>
                    string.Equals(o.Type, d.Type, StringComparison.Ordinal)
                ) ?? d
            )
            .ToArray();

        return CreateService(claims);
    }

    private static WebApiCurrentUserInfoService CreateService(params Claim[] claims)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")),
        };

        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(httpContext);

        return new WebApiCurrentUserInfoService(accessor);
    }
}
