using System.Net;
using System.Net.Http.Json;
using System.Text;
using Bogus;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.InternalServices.Identity;

namespace UKPS.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class OrganisationEndpointTests : DatabaseTestBase
{
    private readonly HttpClient _httpClient;

    public OrganisationEndpointTests(PostgresFixture fixture)
        : base(fixture)
    {
        _httpClient = fixture.Factory.CreateClient();
    }

    [Fact]
    public async Task GetOrganisationById_OrganisationExists_ReturnsOkWithDto()
    {
        DateTime createdAt = new(2026, 6, 19, 12, 50, 1, DateTimeKind.Utc);
        DateTime lastActive = new(2026, 6, 20, 12, 50, 1, DateTimeKind.Utc);
        var organisation = new Organisation
        {
            Id = 1,
            OrganisationName = "Gov Pharma Ltd",
            OrganisationType = OrganisationType.PharmaCompany,
            AllowedPharmaceuticalEntity = PharmaceuticalEntity.Both,
            HeadOfficeAddress = "10 Downing Street\nLondon\nSW1A 2AA",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
            Status = UserOrgStatus.Active,
            LastActive = lastActive,
            CreatedAt = createdAt,
        };
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var uri = new Uri("/organisations/1", UriKind.Relative);
        HttpResponseMessage response = await _httpClient.GetAsync(
            uri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        OrganisationDetailsDto? dto =
            await response.Content.ReadFromJsonAsync<OrganisationDetailsDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        dto.ShouldNotBeNull();
        var expectedDto = new OrganisationDetailsDto
        {
            Id = organisation.Id,
            OrganisationName = organisation.OrganisationName,
            OrganisationType = organisation.OrganisationType,
            AllowedPharmaceuticalEntity = organisation.AllowedPharmaceuticalEntity,
            HeadOfficeAddress = organisation.HeadOfficeAddress,
            HeadOfficeEmail = organisation.HeadOfficeEmail,
            HeadOfficeTelephone = organisation.HeadOfficeTelephone,
            Status = organisation.Status,
            LastActive = organisation.LastActive,
            CreatedAt = organisation.CreatedAt,
        };
        dto.ShouldBe(expectedDto);
    }

    [Fact]
    public async Task GetOrganisationById_OrganisationExists_ReturnsEnumsAsStrings()
    {
        Organisation organisation = new OrganisationFaker()
            .Generate()
            .Update(x =>
            {
                x.Id = 1;
                x.OrganisationType = OrganisationType.PharmaCompany;
                x.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Both;
                x.Status = UserOrgStatus.Active;
            });
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var uri = new Uri("/organisations/1", UriKind.Relative);
        HttpResponseMessage response = await _httpClient.GetAsync(
            uri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string json = await response.Content.ReadAsStringAsync(
            TestContext.Current.CancellationToken
        );
        json.ShouldContain("\"organisationType\":\"PharmaCompany\"");
        json.ShouldContain("\"allowedPharmaceuticalEntity\":\"Both\"");
        json.ShouldContain("\"status\":\"Active\"");
    }

    [Fact]
    public async Task GetOrganisationById_OrganisationDoesNotExist_ReturnsNotFound()
    {
        var uri = new Uri("/organisations/999999", UriKind.Relative);
        HttpResponseMessage response = await _httpClient.GetAsync(
            uri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateOrganisationDetails_ValidBody_ReturnsOkAndPersistsChanges()
    {
        Organisation organisation = new OrganisationFaker().Generate().Update(x => x.Id = 1);
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        UpdateOrganisationDetailsDto updateDto = new()
        {
            OrganisationName = "New Pharma Ltd",
            HeadOfficeAddress = "1 New Street\nLondon\nEC1A 1AA",
            HeadOfficeEmail = "new@example.com",
            HeadOfficeTelephone = "020 1111 1111",
        };
        var uri = new Uri("/organisations/1", UriKind.Relative);

        HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            uri,
            updateDto,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        OrganisationDetailsDto? dto =
            await response.Content.ReadFromJsonAsync<OrganisationDetailsDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        dto.ShouldNotBeNull();
        dto.OrganisationName.ShouldBe("New Pharma Ltd");

        await using AppDbContext verifyContext = Fixture.CreateContext();
        Organisation saved = await verifyContext.Organisations.SingleAsync(
            o => o.Id == 1,
            TestContext.Current.CancellationToken
        );
        saved.OrganisationName.ShouldBe("New Pharma Ltd");
        saved.HeadOfficeAddress.ShouldBe("1 New Street\nLondon\nEC1A 1AA");
        saved.HeadOfficeEmail.ShouldBe("new@example.com");
        saved.HeadOfficeTelephone.ShouldBe("020 1111 1111");
    }

    [Fact]
    public async Task UpdateOrganisationDetails_OrganisationDoesNotExist_ReturnsNotFound()
    {
        UpdateOrganisationDetailsDto updateDto = CreateValidUpdateDto();
        var uri = new Uri("/organisations/999999", UriKind.Relative);

        HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            uri,
            updateDto,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateOrganisationDetails_InvalidEmail_ReturnsBadRequest()
    {
        Organisation organisation = new OrganisationFaker().Generate().Update(x => x.Id = 1);
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        UpdateOrganisationDetailsDto updateDto = new()
        {
            OrganisationName = "Gov Pharma Ltd",
            HeadOfficeAddress = "1 High Street",
            HeadOfficeEmail = "not-an-email",
            HeadOfficeTelephone = "020 1234 5678",
        };
        var uri = new Uri("/organisations/1", UriKind.Relative);

        HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            uri,
            updateDto,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateOrganisationDetails_WhitespaceOnlyAddress_ReturnsBadRequest()
    {
        Organisation organisation = new OrganisationFaker().Generate().Update(x => x.Id = 1);
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        UpdateOrganisationDetailsDto updateDto = new()
        {
            OrganisationName = "Gov Pharma Ltd",
            HeadOfficeAddress = "   ",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };
        var uri = new Uri("/organisations/1", UriKind.Relative);

        HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            uri,
            updateDto,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DeactivateMembership_ValidRequest_ReturnsOkAndPersistsInactiveStatus()
    {
        UserOrgMembership membership = await SeedMembership(
            overrideMembershipFaker: new UserOrgMembershipFaker()
                .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                .RuleFor(x => x.UserRole, _ => UserRole.Standard)
        );
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/deactivate",
            UriKind.Relative
        );

        HttpResponseMessage response = await _httpClient.PatchAsync(
            uri,
            null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        OrganisationMembershipDto? dto =
            await response.Content.ReadFromJsonAsync<OrganisationMembershipDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        dto.ShouldNotBeNull();
        dto.Status.ShouldBe(UserOrgStatus.Deactivated);

        await using AppDbContext verifyContext = Fixture.CreateContext();
        UserOrgMembership saved = await verifyContext.UserOrgMemberships.SingleAsync(
            m => m.Id == membership.Id,
            TestContext.Current.CancellationToken
        );
        saved.Status.ShouldBe(UserOrgMembershipStatus.Deactivated);
    }

    [Fact]
    public async Task DeactivateMembership_OrganisationIdDoesNotMatch_ReturnsNotFound()
    {
        UserOrgMembership membership = await SeedMembership();
        var uri = new Uri(
            $"/organisations/999999/memberships/{membership.Id}/deactivate",
            UriKind.Relative
        );

        HttpResponseMessage response = await _httpClient.PatchAsync(
            uri,
            null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateUserRole_ValidRequest_ReturnsOkAndPersistsRole()
    {
        UserOrgMembership membership = await SeedMembership();
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/update-role",
            UriKind.Relative
        );
        UpdateOrgMembershipUserRoleCommandDto command = new() { UserRole = UserRole.Champion };

        HttpResponseMessage response = await _httpClient.PatchAsJsonAsync(
            uri,
            command,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        OrganisationMembershipDto? dto =
            await response.Content.ReadFromJsonAsync<OrganisationMembershipDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        dto.ShouldNotBeNull();
        dto.UserRole.ShouldBe(UserRole.Champion);

        await using AppDbContext verifyContext = Fixture.CreateContext();
        UserOrgMembership saved = await verifyContext.UserOrgMemberships.SingleAsync(
            m => m.Id == membership.Id,
            TestContext.Current.CancellationToken
        );
        saved.UserRole.ShouldBe(UserRole.Champion);
    }

    [Fact]
    public async Task UpdateUserRole_MembershipDoesNotExist_ReturnsNotFound()
    {
        UserOrgMembership membership = await SeedMembership();
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/999999/update-role",
            UriKind.Relative
        );
        UpdateOrgMembershipUserRoleCommandDto command = new() { UserRole = UserRole.Champion };

        HttpResponseMessage response = await _httpClient.PatchAsJsonAsync(
            uri,
            command,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateUserRole_InvalidEnumValue_ReturnsBadRequest()
    {
        UserOrgMembership membership = await SeedMembership();
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/update-role",
            UriKind.Relative
        );
        using StringContent content = new(
            """{"userRole":"NotARole"}""",
            Encoding.UTF8,
            "application/json"
        );

        HttpResponseMessage response = await _httpClient.PatchAsync(
            uri,
            content,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateUserRole_NumericEnumValue_ReturnsBadRequest()
    {
        UserOrgMembership membership = await SeedMembership();
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/update-role",
            UriKind.Relative
        );
        using StringContent content = new("""{"userRole":1}""", Encoding.UTF8, "application/json");

        HttpResponseMessage response = await _httpClient.PatchAsync(
            uri,
            content,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateUserRole_StandardUser_ReturnsForbiddenProblem()
    {
        UserOrgMembership membership = await SeedMembership();
        AuthenticateAs(UserRole.Standard, membership.OrganisationId);
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/update-role",
            UriKind.Relative
        );
        UpdateOrgMembershipUserRoleCommandDto command = new() { UserRole = UserRole.Champion };

        HttpResponseMessage response = await _httpClient.PatchAsJsonAsync(
            uri,
            command,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public async Task UpdateUserRole_ChampionManagingSuperUser_ReturnsForbiddenProblem()
    {
        UserOrgMembership membership = await SeedMembership(
            new UserOrgMembershipFaker().RuleFor(x => x.UserRole, _ => UserRole.Super)
        );
        AuthenticateAs(UserRole.Champion, membership.OrganisationId);
        var uri = new Uri(
            $"/organisations/{membership.OrganisationId}/memberships/{membership.Id}/update-role",
            UriKind.Relative
        );
        UpdateOrgMembershipUserRoleCommandDto command = new() { UserRole = UserRole.Standard };

        HttpResponseMessage response = await _httpClient.PatchAsJsonAsync(
            uri,
            command,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(999999)]
    public async Task GetOrganisationById_ChampionOfAnotherOrganisation_ReturnsForbiddenWhetherOrNotItExists(
        int organisationId
    )
    {
        await SeedMembership();
        AuthenticateAs(UserRole.Champion, organisationId: 2);

        HttpResponseMessage response = await _httpClient.GetAsync(
            new Uri($"/organisations/{organisationId}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(999999)]
    public async Task UpdateOrganisationDetails_ChampionOfAnotherOrganisation_ReturnsForbiddenWhetherOrNotItExists(
        int organisationId
    )
    {
        await SeedMembership();
        AuthenticateAs(UserRole.Champion, organisationId: 2);

        HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            new Uri($"/organisations/{organisationId}", UriKind.Relative),
            CreateValidUpdateDto(),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static UpdateOrganisationDetailsDto CreateValidUpdateDto() =>
        new()
        {
            OrganisationName = "Gov Pharma Ltd",
            HeadOfficeAddress = "1 High Street",
            HeadOfficeEmail = "info@pharma.gov.uk",
            HeadOfficeTelephone = "020 1234 5678",
        };

    private async Task<UserOrgMembership> SeedMembership(
        Faker<UserOrgMembership>? overrideMembershipFaker = null
    )
    {
        // Both FKs are Restrict, so the parent User and Organisation rows must exist first.
        User user = new UserFaker()
            .Generate()
            .Update(x =>
            {
                x.Id = 1;
                x.WorkEmail = "member@example.com";
            });
        Context.Users.Add(user);
        // Membership changes record the caller on their audit rows, so the caller needs a user row.
        string callerUsername = TestAuthenticationOptions
            .DefaultClaims.Single(c =>
                string.Equals(c.Type, UkpsClaimTypes.Username, StringComparison.Ordinal)
            )
            .Value;
        Context.Users.Add(
            new UserFaker()
                .RuleFor(x => x.CognitoUsername, CognitoUsername.Parse(callerUsername))
                .Generate()
                .Update(x => x.Id = 2)
        );
        Organisation organisation = new OrganisationFaker().Generate().Update(x => x.Id = 1);
        Context.Organisations.Add(organisation);
        await Context.SaveChangesAsync();

        UserOrgMembership membership = (overrideMembershipFaker ?? new UserOrgMembershipFaker())
            .Generate()
            .Update(x =>
            {
                x.Id = 1;
                x.UserId = 1;
                x.OrganisationId = 1;
                x.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Both;
            });
        Context.UserOrgMemberships.Add(membership);
        await Context.SaveChangesAsync();
        return membership;
    }

    [Fact]
    public async Task CreateOrganisation_FieldsMissing_ReturnsBadRequest()
    {
        var uri = new Uri($"/organisations", UriKind.Relative);
        using StringContent content = new(
            """{"OrganisationName":""}""",
            Encoding.UTF8,
            "application/json"
        );
        HttpResponseMessage response = await _httpClient.PostAsync(
            uri,
            content,
            TestContext.Current.CancellationToken
        );
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
