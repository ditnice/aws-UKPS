using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.CustomResponses;
using UKPS.Api.WebApi.InternalServices.Identity;

namespace UKPS.Api.Tests.Integration;

[Collection(DatabaseCollection.Name)]
public class OrganisationRegistrationReviewEndpointTests : DatabaseTestBase
{
    private readonly HttpClient _httpClient;

    public OrganisationRegistrationReviewEndpointTests(PostgresFixture fixture)
        : base(fixture)
    {
        _httpClient = fixture.Factory.CreateClient();
    }

    [Theory]
    [InlineData("/organisations/registrations")]
    [InlineData("/organisations/registrations/1")]
    [InlineData("/organisations/registrations/scopes")]
    public async Task Get_WhenCallerIsNotAnApprovalBody_ReturnsForbidden(string path)
    {
        HttpResponseMessage response = await _httpClient.GetAsync(
            new Uri(path, UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetOrganisationRegistrations_WhenCallerActsForAnApprovalBody_ReturnsTheRequests()
    {
        Organisation organisation = new OrganisationFaker().Generate();
        organisation.OrganisationType = OrganisationType.PharmaCompany;
        organisation.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Vaccines;
        organisation.Status = UserOrgStatus.RequestedAccess;
        organisation.ApprovalBody = null;
        await AddEntity(organisation, TestContext.Current.CancellationToken);
        OrganisationRegistrationRequest request = await AddEntity(
            new OrganisationRegistrationRequest
            {
                OrganisationId = organisation.Id,
                OrganisationType = OrganisationType.PharmaCompany,
                AllowedPharmaceuticalEntity = PharmaceuticalEntity.Vaccines,
                ChampionFullName = "Jo Bloggs",
                ChampionEmail = "jo.bloggs@acme.example",
                ChampionTelephone = "07700 900 111",
                SignatoryName = "Jane Smith",
                SignatoryEmail = "jane.smith@acme.example",
                SignatoryJobTitle = "Director",
                CreatedAt = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc),
            },
            TestContext.Current.CancellationToken
        );
        Fixture.Factory.AuthOptions.Claims.Add(
            new Claim(UkpsClaimTypes.ApprovalBody, nameof(ApprovalBody.Jcvi))
        );

        HttpResponseMessage response = await _httpClient.GetAsync(
            new Uri("/organisations/registrations", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<
            PaginatedResponseDto<OrganisationRegistrationListItemDto>
        >(TestJsonOptions.Default, TestContext.Current.CancellationToken);
        var item = page.ShouldNotBeNull().Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(request.Id);
        item.OrganisationName.ShouldBe(organisation.OrganisationName);
        item.CanManage.ShouldBeTrue();
    }

    [Fact]
    public async Task GetOrganisationRegistrationScopes_WhenCallerActsForAnApprovalBody_ReturnsTheScopes()
    {
        Fixture.Factory.AuthOptions.Claims.Add(
            new Claim(UkpsClaimTypes.ApprovalBody, nameof(ApprovalBody.Abpi))
        );

        HttpResponseMessage response = await _httpClient.GetAsync(
            new Uri("/organisations/registrations/scopes", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var scopes = await response.Content.ReadFromJsonAsync<OrganisationRegistrationType[]>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        scopes.ShouldBe([
            OrganisationRegistrationType.TreatmentMedicines,
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
        ]);
    }

    [Theory]
    [InlineData("approve")]
    [InlineData("reject")]
    [InlineData("overturn-rejection")]
    [InlineData("scope")]
    public async Task Patch_WhenCallerIsNotAnApprovalBody_ReturnsForbidden(string action)
    {
        HttpResponseMessage response = await _httpClient.PatchAsJsonAsync(
            new Uri($"/organisations/registrations/1/{action}", UriKind.Relative),
            new { scope = nameof(OrganisationRegistrationType.HorizonScanning) },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RejectOrganisationRegistration_WithoutABody_RejectsTheRequest()
    {
        await AddCaller();
        OrganisationRegistrationRequest request = await AddVaccinesRegistration();
        ActAsJcvi();

        HttpResponseMessage response = await _httpClient.PatchAsync(
            new Uri($"/organisations/registrations/{request.Id}/reject", UriKind.Relative),
            content: null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ApproveOrganisationRegistration_ApprovesOnceThenConflicts()
    {
        OrganisationRegistrationRequest request = await AddVaccinesRegistration();
        await AddCaller();
        ActAsJcvi();
        var uri = new Uri($"/organisations/registrations/{request.Id}/approve", UriKind.Relative);

        HttpResponseMessage approved = await _httpClient.PatchAsync(
            uri,
            null,
            TestContext.Current.CancellationToken
        );
        HttpResponseMessage again = await _httpClient.PatchAsync(
            uri,
            null,
            TestContext.Current.CancellationToken
        );

        approved.StatusCode.ShouldBe(HttpStatusCode.OK);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        JsonElement problem = await again.Content.ReadFromJsonAsync<JsonElement>(
            TestContext.Current.CancellationToken
        );
        problem
            .GetProperty(ControllerProblemExtensions.CodeExtension)
            .GetString()
            .ShouldBe("action_not_permitted");
    }

    private void ActAsJcvi() =>
        Fixture.Factory.AuthOptions.Claims.Add(
            new Claim(UkpsClaimTypes.ApprovalBody, nameof(ApprovalBody.Jcvi))
        );

    // Decisions record the reviewer, so the caller needs a user row.
    private Task<User> AddCaller()
    {
        string callerUsername = TestAuthenticationOptions
            .DefaultClaims.Single(c =>
                string.Equals(c.Type, UkpsClaimTypes.Username, StringComparison.Ordinal)
            )
            .Value;
        return AddEntity(
            new UserFaker()
                .RuleFor(x => x.CognitoUsername, CognitoUsername.Parse(callerUsername))
                .Generate(),
            TestContext.Current.CancellationToken
        );
    }

    private async Task<OrganisationRegistrationRequest> AddVaccinesRegistration()
    {
        Organisation organisation = new OrganisationFaker().Generate();
        organisation.OrganisationType = OrganisationType.PharmaCompany;
        organisation.AllowedPharmaceuticalEntity = PharmaceuticalEntity.Vaccines;
        organisation.Status = UserOrgStatus.RequestedAccess;
        organisation.ApprovalBody = null;
        await AddEntity(organisation, TestContext.Current.CancellationToken);
        return await AddEntity(
            new OrganisationRegistrationRequest
            {
                OrganisationId = organisation.Id,
                OrganisationType = OrganisationType.PharmaCompany,
                AllowedPharmaceuticalEntity = PharmaceuticalEntity.Vaccines,
                ChampionFullName = "Jo Bloggs",
                ChampionEmail = "jo.bloggs@acme.example",
                ChampionTelephone = "07700 900 111",
                SignatoryName = "Jane Smith",
                SignatoryEmail = "jane.smith@acme.example",
                SignatoryJobTitle = "Director",
                CreatedAt = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Utc),
            },
            TestContext.Current.CancellationToken
        );
    }
}
