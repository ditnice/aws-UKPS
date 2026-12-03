using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Application.Organisations.Errors;
using UKPS.Api.Tests.Utilities.Fixtures;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class OrganisationRegistrationControllerTests
    : IClassFixture<WebApplicationFactory<Program>>,
        IAsyncDisposable
{
    private const string RegistrationsUrl = "organisations/registrations";

    private static readonly RegisterOrganisationCommandDto _command = new()
    {
        OrganisationType = OrganisationRegistrationType.HorizonScanning,
        OrganisationName = "Acme Insights Ltd",
        HeadOfficeAddress = "1 High Street\nLondon",
        HeadOfficeEmail = "office@acme.example",
        HeadOfficeTelephone = "07845796823",
        SigningAuthorityName = "Jane Smith",
        SigningAuthorityRole = "Director",
        SigningAuthorityEmail = "jane.smith@acme.example",
        ChampionFullName = "Jo Bloggs",
        ChampionEmail = "jo.bloggs@acme.example",
        ChampionTelephone = "07845796824",
    };

    private static readonly Dictionary<
        string,
        (Func<RegisterOrganisationCommandDto, RegisterOrganisationCommandDto> Modify, string Field)
    > _invalidCommands = new(StringComparer.Ordinal)
    {
        ["OrganisationName empty"] = (x => x with { OrganisationName = "" }, "OrganisationName"),
        ["OrganisationName whitespace"] = (
            x => x with { OrganisationName = "   " },
            "OrganisationName"
        ),
        ["HeadOfficeAddress whitespace"] = (
            x => x with { HeadOfficeAddress = "\n " },
            "HeadOfficeAddress"
        ),
        ["HeadOfficeEmail invalid"] = (
            x => x with { HeadOfficeEmail = "office@" },
            "HeadOfficeEmail"
        ),
        ["HeadOfficeTelephone invalid"] = (
            x => x with { HeadOfficeTelephone = "0123" },
            "HeadOfficeTelephone"
        ),
        ["SigningAuthorityName empty"] = (
            x => x with { SigningAuthorityName = "" },
            "SigningAuthorityName"
        ),
        ["SigningAuthorityRole whitespace"] = (
            x => x with { SigningAuthorityRole = "  " },
            "SigningAuthorityRole"
        ),
        ["SigningAuthorityEmail invalid"] = (
            x => x with { SigningAuthorityEmail = "jane@" },
            "SigningAuthorityEmail"
        ),
        ["ChampionFullName whitespace"] = (
            x => x with { ChampionFullName = " " },
            "ChampionFullName"
        ),
        ["ChampionEmail empty"] = (x => x with { ChampionEmail = "" }, "ChampionEmail"),
        ["ChampionTelephone invalid"] = (
            x => x with { ChampionTelephone = "0123" },
            "ChampionTelephone"
        ),
    };

    public static TheoryData<string> InvalidCommandCases => new(_invalidCommands.Keys);

    private readonly IOrganisationRegistrationService _serviceMock =
        Substitute.For<IOrganisationRegistrationService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public OrganisationRegistrationControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOrganisationRegistrationService>();
                services.AddSingleton(_serviceMock);
            });
            builder.ConfigureNoDatabase();
            builder.UseSetting("AWS:LoadSecrets", $"{false}");
        });
        _client = _factory.CreateClient();

        _serviceMock
            .RegisterOrganisation(
                Arg.Any<RegisterOrganisationCommandDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<RegisterOrganisationError>.Ok());
    }

    // Each test builds its own host, so it is disposed straight away rather than with the class
    // fixture, which would hold every host's file watchers open until the class finishes.
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private Task<HttpResponseMessage> PostRegistration(RegisterOrganisationCommandDto command) =>
        _client.PostAsJsonAsync(
            RegistrationsUrl,
            command,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

    [Fact]
    public async Task RegisterOrganisation_WithoutSigningIn_ReturnsNoContent()
    {
        HttpResponseMessage response = await PostRegistration(_command);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _serviceMock.Received(1).RegisterOrganisation(_command, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RegisterOrganisation_NameConflict_ReturnsConflictProblem()
    {
        _serviceMock
            .RegisterOrganisation(
                Arg.Any<RegisterOrganisationCommandDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<RegisterOrganisationError>.Err(
                    new RegisterOrganisationError.OrganisationNameConflict()
                )
            );

        HttpResponseMessage response = await PostRegistration(_command);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        ProblemDetails? problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Title.ShouldBe("Organisation already registered");
    }

    [Theory]
    [MemberData(nameof(InvalidCommandCases))]
    public async Task RegisterOrganisation_InvalidCommand_ReturnsBadRequest(string caseName)
    {
        (
            Func<RegisterOrganisationCommandDto, RegisterOrganisationCommandDto> modify,
            string field
        ) = _invalidCommands[caseName];

        HttpResponseMessage response = await PostRegistration(modify(_command));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        IDictionary<string, string[]> errors =
            await response.Content.ShouldContainValidationErrors();
        errors.ShouldContainKey(field);
        await _serviceMock
            .DidNotReceiveWithAnyArgs()
            .RegisterOrganisation(default!, TestContext.Current.CancellationToken);
    }
}
