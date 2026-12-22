using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bogus;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.RecordForms.Dtos;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Persistence.FormAnnotations;
using UKPS.Api.Tests.Application.Records;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.InternalServices.Authentication;
using CompanyCodesResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Records.Dtos.CompanyCodeSuggestionsDto,
    UKPS.Api.Application.Records.Errors.GetRecordsError
>;
using CreateRecordResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Records.Dtos.CreateRecordDto,
    UKPS.Api.Application.Records.Errors.CreateRecordError
>;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class RecordControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const int OrganisationId = 1;
    private const string RecordsUrl = "/records/organisations";
    private static readonly string _companyCodesUrl =
        $"{RecordsUrl}/{OrganisationId}/company-codes";

    private static readonly Dictionary<
        string,
        Func<CreateRecordCommand, CreateRecordCommand>
    > _invalidCreateRecordCommandModifiers = new(StringComparer.Ordinal)
    {
        ["CompanyCode empty"] = x => x with { CompanyCode = "" },
        ["CompanyCode null"] = x => x with { CompanyCode = null! },
        ["CompanyCode whitespace"] = x => x with { CompanyCode = "   " },
        ["GenericNames empty"] = x => x with { GenericNames = [] },
        ["GenericNames null"] = x => x with { GenericNames = null! },
        ["GenericNames empty item"] = x => x with { GenericNames = [""] },
        ["GenericNames whitespace item"] = x => x with { GenericNames = ["\n\n"] },
        ["OtherIdentifiers empty item"] = x => x with { OtherIdentifiers = [""] },
        ["OtherIdentifiers whitespace item"] = x => x with { OtherIdentifiers = ["   "] },
        ["GenericNames duplicate items"] = x =>
            x with
            {
                GenericNames = ["not-distinct", "not-distinct"],
            },
        ["GenericNames duplicate items differing by case"] = x =>
            x with
            {
                GenericNames = ["not-distinct", "NOT-DISTINCT"],
            },
        ["BrandedName empty"] = x => x with { BrandedName = "" },
        ["BrandedName whitespace"] = x => x with { BrandedName = "   " },
        ["CompanyCode too long"] = x => x with { CompanyCode = new string('e', 2001) },
        ["BrandedName too long"] = x => x with { BrandedName = new string('e', 2001) },
        ["GenericNames item too long"] = x => x with { GenericNames = [new string('e', 2001)] },
        ["OtherIdentifiers item too long"] = x =>
            x with
            {
                OtherIdentifiers = [new string('e', 2001)],
            },
        ["RecordTitle empty"] = x => x with { RecordTitle = "" },
        ["RecordTitle whitespace"] = x => x with { RecordTitle = "   " },
        ["RecordTitle null"] = x => x with { RecordTitle = null! },
        ["RecordTitle too long"] = x => x with { RecordTitle = new string('e', 101) },
    };

    public static TheoryData<string> InvalidCreateRecordCommandCases =>
        new(_invalidCreateRecordCommandModifiers.Keys);

    private readonly IRecordService _mockRecordService = Substitute.For<IRecordService>();
    private readonly IRecordViewService _mockRecordViewService =
        Substitute.For<IRecordViewService>();
    private readonly IRecordCreationService _mockRecordCreationService =
        Substitute.For<IRecordCreationService>();
    private readonly IRecordStatusService _mockRecordStatusService =
        Substitute.For<IRecordStatusService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;
    private readonly CreateRecordCommandFaker _createRecordCommandFaker = new();
    private readonly CreateRecordDto _defaultCreateRecordDto = new CreateRecordDto
    {
        RecordId = 1,
        CanEditContent = true,
    };

    public RecordControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IRecordService>();
                services.AddSingleton(_mockRecordService);
                services.RemoveAll<IRecordViewService>();
                services.AddSingleton(_mockRecordViewService);
                services.RemoveAll<IRecordCreationService>();
                services.AddSingleton(_mockRecordCreationService);
                services.RemoveAll<IRecordStatusService>();
                services.AddSingleton(_mockRecordStatusService);
            });
            builder.ConfigureNoDatabase();
            builder.UseSetting("AWS:LoadSecrets", $"{false}");
            builder.UseSetting(
                $"{DevAuthenticationOptions.SectionName}:{nameof(DevAuthenticationOptions.IsEnabled)}",
                $"{true}"
            );
        });
        _client = _factory.CreateClient();

        _mockRecordService
            .GetOrganisationRecords(
                Arg.Any<int>(),
                Arg.Any<GetRecordsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError>.Ok(
                    CreatePaginatedResponse()
                )
            );
        _mockRecordCreationService
            .CreateRecord(Arg.Any<CreateRecordCommand>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecordResult.Ok(_defaultCreateRecordDto));
    }

    // Each test builds its own host, so it is disposed straight away rather than with the class
    // fixture, which would hold every host's file watchers open until the class finishes.
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task GetRecords_ReturnsOk_WhenRecordsExist()
    {
        PaginatedResponseDto<RecordListItemDto> expected = CreatePaginatedResponse();
        _mockRecordService
            .GetOrganisationRecords(
                Arg.Any<int>(),
                Arg.Any<GetRecordsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError>.Ok(expected));

        var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var content = await response.Content.ReadFromJsonAsync<
            PaginatedResponseDto<RecordListItemDto>
        >(TestJsonOptions.Default, TestContext.Current.CancellationToken);

        content.ShouldNotBeNull();
        ShouldBeEquivalentTo(expected, content);
    }

    [Fact]
    public async Task GetRecords_ReturnsNotFound_WhenOrganisationNotFound()
    {
        _mockRecordService
            .GetOrganisationRecords(
                Arg.Any<int>(),
                Arg.Any<GetRecordsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError>.Err(
                    new GetRecordsError.OrganisationNotFound(1)
                )
            );

        var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRecords_ReturnsForbidden_WhenNotAllowed()
    {
        _mockRecordService
            .GetOrganisationRecords(
                Arg.Any<int>(),
                Arg.Any<GetRecordsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError>.Err(
                    new GetRecordsError.NotAllowed(1)
                )
            );

        var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", CreateQuery());
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetRecords_PassesQueryValuesToService()
    {
        _mockRecordService
            .GetOrganisationRecords(
                Arg.Any<int>(),
                Arg.Any<GetRecordsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<PaginatedResponseDto<RecordListItemDto>, GetRecordsError>.Ok(
                    CreatePaginatedResponse()
                )
            );

        GetRecordsQueryDtoFaker faker = new();
        foreach (var _ in Enumerable.Range(0, 50))
        {
            _mockRecordService.ClearReceivedCalls();
            var query = faker.Generate();
            var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", query);
            await _client.GetAsync(url, TestContext.Current.CancellationToken);

            await _mockRecordService
                .Received(1)
                .GetOrganisationRecords(
                    Arg.Any<int>(),
                    Arg.Do<GetRecordsQueryDto>(x => x.ShouldBeEquivalentTo(query)),
                    Arg.Any<CancellationToken>()
                );
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetRecords_ReturnsBadRequest_WhenPageIsLessThanOne(int page)
    {
        var query = CreateQuery() with { Page = page };
        var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", query);
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task GetRecords_ReturnsBadRequest_WhenPageSizeIsOutsideAllowedRange(int pageSize)
    {
        var query = CreateQuery() with { PageSize = pageSize };
        var url = AppendQueryParams($"{RecordsUrl}/{OrganisationId}", query);
        var response = await _client.GetAsync(url, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetCompanyCodes_ReturnsOk_WithTheServiceSuggestions()
    {
        CompanyCodeSuggestionsDto expected = new() { Items = ["ABC-123", "XABC-9"] };
        SetUpCompanyCodes(CompanyCodesResult.Ok(expected));

        var response = await GetCompanyCodes("search=abc");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<CompanyCodeSuggestionsDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull();
        content.Items.ShouldBe(expected.Items);
    }

    [Fact]
    public async Task GetCompanyCodes_PassesRouteAndQueryValuesToService()
    {
        SetUpCompanyCodes(CompanyCodesResult.Ok(new CompanyCodeSuggestionsDto { Items = [] }));

        await GetCompanyCodes("search=ab%25c&limit=5");

        await _mockRecordService
            .Received(1)
            .GetOrganisationCompanyCodes(
                OrganisationId,
                Arg.Is<GetCompanyCodeSuggestionsQueryDto>(x => x.Search == "ab%c" && x.Limit == 5),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetCompanyCodes_ReturnsNotFound_WhenOrganisationNotFound()
    {
        SetUpCompanyCodes(
            CompanyCodesResult.Err(new GetRecordsError.OrganisationNotFound(OrganisationId))
        );

        var response = await GetCompanyCodes("search=abc");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetCompanyCodes_ReturnsForbidden_WhenNotAllowed()
    {
        SetUpCompanyCodes(CompanyCodesResult.Err(new GetRecordsError.NotAllowed(OrganisationId)));

        var response = await GetCompanyCodes("search=abc");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("limit=0")]
    [InlineData("limit=21")]
    [InlineData("limit=-1")]
    public async Task GetCompanyCodes_ReturnsBadRequest_WhenLimitIsOutsideAllowedRange(string limit)
    {
        var response = await GetCompanyCodes($"search=abc&{limit}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockRecordService
            .DidNotReceiveWithAnyArgs()
            .GetOrganisationCompanyCodes(default, default!, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task GetCompanyCodes_ReturnsBadRequest_WhenSearchIsTooLong()
    {
        var response = await GetCompanyCodes($"search={new string('a', 201)}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockRecordService
            .DidNotReceiveWithAnyArgs()
            .GetOrganisationCompanyCodes(default, default!, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> GetCompanyCodes(string query) =>
        _client.GetAsync(
            new Uri($"{_companyCodesUrl}?{query}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

    private void SetUpCompanyCodes(CompanyCodesResult result) =>
        _mockRecordService
            .GetOrganisationCompanyCodes(
                Arg.Any<int>(),
                Arg.Any<GetCompanyCodeSuggestionsQueryDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);

    [Fact]
    public async Task CreateRecord_ShouldPassProvidedValuesToTheService()
    {
        CreateRecordCommand command = _createRecordCommandFaker.Generate();
        _ = await SendCreateRecordRequest(command);

        await _mockRecordCreationService
            .Received(1)
            .CreateRecord(
                Arg.Is<CreateRecordCommand>(x =>
                    x.OrganisationId == command.OrganisationId
                    && x.CompanyCode == command.CompanyCode
                    && x.OtherIdentifiers.SequenceEqual(command.OtherIdentifiers)
                    && x.BrandedName == command.BrandedName
                    && x.GenericNames.SequenceEqual(command.GenericNames)
                    && x.RecordTitle == command.RecordTitle
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task CreateRecord_WhenSuccessful_ShouldReturnValuesFromTheService()
    {
        var response = await SendCreateRecordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<CreateRecordDto>(
            TestContext.Current.CancellationToken
        );

        content.ShouldBe(_defaultCreateRecordDto);
    }

    [Fact]
    public async Task CreateRecord_WhenServiceReturnsNotAuthorisedError_ReturnsNotAuthorisedResponse()
    {
        _mockRecordCreationService
            .CreateRecord(Arg.Any<CreateRecordCommand>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecordResult.Err(new CreateRecordError.NotAuthorised()));

        var response = await SendCreateRecordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CreateRecord_WhenOrganisationDoesNotExist_ReturnsBadRequestResponse()
    {
        _mockRecordCreationService
            .CreateRecord(Arg.Any<CreateRecordCommand>(), Arg.Any<CancellationToken>())
            .Returns(CreateRecordResult.Err(new CreateRecordError.OrganisationDoesNotExist()));

        var response = await SendCreateRecordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.ShouldContainKey(nameof(CreateRecordCommand.OrganisationId));
    }

    [Fact]
    public async Task CreateRecord_WhenOrganisationIdIsMissing_ReturnsBadRequestResponse()
    {
        JsonObject body = JsonSerializer
            .SerializeToNode(_createRecordCommandFaker.Generate(), JsonSerializerOptions.Web)!
            .AsObject();
        body.Remove("organisationId");

        var response = await _client.PostAsJsonAsync(
            new Uri("/records", UriKind.Relative),
            body,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.ShouldNotBeEmpty();
        await _mockRecordCreationService
            .DidNotReceive()
            .CreateRecord(Arg.Any<CreateRecordCommand>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(InvalidCreateRecordCommandCases))]
    public async Task CreateRecord_WhenTheCommandIsInvalid_ReturnsBadRequestResponse(
        string invalidCase
    )
    {
        var command = _invalidCreateRecordCommandModifiers[invalidCase]
            (_createRecordCommandFaker.Generate());

        var response = await SendCreateRecordRequest(command);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.ShouldNotBeEmpty();
        await _mockRecordCreationService
            .DidNotReceive()
            .CreateRecord(Arg.Any<CreateRecordCommand>(), Arg.Any<CancellationToken>());
    }

    private static RecordOverviewDto Overview =>
        new()
        {
            RecordId = 1,
            OrganisationId = OrganisationId,
            RecordType = RecordType.Medicine,
            RecordStatus = RecordStatus.Published,
            DisplayStatus = RecordDisplayStatus.Draft,
            ReviewedAt = null,
            CanEditContent = true,
            Actions = [RecordAction.Update, RecordAction.ViewTimeline],
            NextUpdateDue = null,
            CompanyCode = "ABC-123",
            RecordTitle = "A record",
            RequestedChanges = null,
        };

    [Fact]
    public async Task GetRecordDetail_ReturnsOk_WhenRecordExists()
    {
        RecordDetailDto expected = new()
        {
            Overview = Overview,
            Sections =
            [
                new RecordAnswersSectionDto
                {
                    Id = "section",
                    Title = "Section",
                    Optional = false,
                    Tasks =
                    [
                        new RecordAnswersTaskDto
                        {
                            Id = "task",
                            Title = "Task",
                            NotApplicable = false,
                            Questions =
                            [
                                new RecordAnswersQuestionDto
                                {
                                    Id = "question",
                                    PageId = "page",
                                    Label = "Question",
                                    Type = FormControl.Text,
                                    Multiple = false,
                                    Values = ["Answer"],
                                    SelectedOptions = null,
                                    ItemLabel = null,
                                    Items = null,
                                    CheckAnswersAddLabel = null,
                                },
                            ],
                        },
                    ],
                },
            ],
        };
        _mockRecordViewService
            .GetRecordDetail(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordDetailDto, GetRecordError>.Ok(expected));

        var response = await _client.GetAsync(
            new Uri("/records/1?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<RecordDetailDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content
            .ShouldNotBeNull()
            .Overview.ShouldBe(expected.Overview with { Actions = content.Overview.Actions });
        content.Overview.Actions.ShouldBe(expected.Overview.Actions);
        content
            .Sections.ShouldHaveSingleItem()
            .Tasks.ShouldHaveSingleItem()
            .Questions.ShouldHaveSingleItem()
            .Values.ShouldBe(["Answer"]);
    }

    [Fact]
    public async Task GetRecordOverview_ReturnsOk_WhenRecordExists()
    {
        _mockRecordViewService
            .GetRecordOverview(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordOverviewDto, GetRecordError>.Ok(Overview));

        var response = await _client.GetAsync(
            new Uri("/records/1/overview?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<RecordOverviewDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull().ShouldBe(Overview with { Actions = content.Actions });
        content.Actions.ShouldBe(Overview.Actions);
    }

    public static TheoryData<GetRecordError> RecordNotFoundErrors =>
        new()
        {
            new GetRecordError.NotFound(1),
            new GetRecordError.RecordTypeMismatch(1, RecordType.Medicine, RecordType.Vaccine),
        };

    [Theory]
    [MemberData(nameof(RecordNotFoundErrors))]
    public async Task GetRecordOverview_ReturnsNotFound_ForEachError(GetRecordError error)
    {
        _mockRecordViewService
            .GetRecordOverview(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordOverviewDto, GetRecordError>.Err(error));

        var response = await _client.GetAsync(
            new Uri("/records/1/overview?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRecordDetail_ReturnsNotFound_WhenRecordNotFound()
    {
        _mockRecordViewService
            .GetRecordDetail(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordDetailDto, GetRecordError>.Err(new GetRecordError.NotFound(1)));

        var response = await _client.GetAsync(
            new Uri("/records/1?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRecordDetail_ReturnsNotFound_WhenRecordTypeDoesNotMatch()
    {
        _mockRecordViewService
            .GetRecordDetail(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(
                Result<RecordDetailDto, GetRecordError>.Err(
                    new GetRecordError.RecordTypeMismatch(
                        1,
                        RecordType.Medicine,
                        RecordType.Vaccine
                    )
                )
            );

        var response = await _client.GetAsync(
            new Uri("/records/1?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRecordDetail_ReturnsNotFound_WhenNotAllowed()
    {
        _mockRecordViewService
            .GetRecordDetail(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordDetailDto, GetRecordError>.Err(new GetRecordError.NotAllowed(1)));

        var response = await _client.GetAsync(
            new Uri("/records/1?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetRecordDetail_InaccessibleAndMissingRecords_ReturnIdenticalResponses()
    {
        _mockRecordViewService
            .GetRecordDetail(1, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordDetailDto, GetRecordError>.Err(new GetRecordError.NotAllowed(1)));
        _mockRecordViewService
            .GetRecordDetail(2, RecordType.Medicine, 4, Arg.Any<CancellationToken>())
            .Returns(Result<RecordDetailDto, GetRecordError>.Err(new GetRecordError.NotFound(2)));

        var inaccessibleResponse = await _client.GetAsync(
            new Uri("/records/1?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );
        var missingResponse = await _client.GetAsync(
            new Uri("/records/2?recordType=Medicine&organisationId=4", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        inaccessibleResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(inaccessibleResponse.StatusCode);

        var inaccessibleBody = (
            await inaccessibleResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        var missingBody = (
            await missingResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();

        // Request-specific tracing metadata does not describe the resource's existence.
        inaccessibleBody.Remove("traceId");
        missingBody.Remove("traceId");
        JsonNode.DeepEquals(inaccessibleBody, missingBody).ShouldBeTrue();
    }

    [Fact]
    public async Task DiscardRecord_WhenSuccessful_ReturnsOk()
    {
        var recordId = 1;

        _mockRecordService
            .DiscardDraftRecord(recordId, Arg.Any<CancellationToken>())
            .Returns(Result<DiscardRecordError>.Ok());

        var response = await SendDiscardRequest(recordId);

        await _mockRecordService
            .Received(1)
            .DiscardDraftRecord(recordId, Arg.Any<CancellationToken>());
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    public static TheoryData<DiscardRecordError, HttpStatusCode> DiscardRecordErrors =>
        new()
        {
            { new DiscardRecordError.RecordNotFound(), HttpStatusCode.NotFound },
            { new DiscardRecordError.NotAllowed(), HttpStatusCode.NotFound },
            { new DiscardRecordError.CannotDiscard(), HttpStatusCode.Forbidden },
            { new DiscardRecordError.InvalidDiscard(), HttpStatusCode.BadRequest },
            { new DiscardRecordError.ConcurrencyError(), HttpStatusCode.Conflict },
        };

    [Theory]
    [MemberData(nameof(DiscardRecordErrors))]
    public async Task DiscardRecord_WhenServiceReturnsError_ReturnsProblem(
        DiscardRecordError error,
        HttpStatusCode expectedStatusCode
    )
    {
        var recordId = 1;

        _mockRecordService
            .DiscardDraftRecord(recordId, Arg.Any<CancellationToken>())
            .Returns(Result<DiscardRecordError>.Err(error));

        var response = await SendDiscardRequest(recordId);

        response.StatusCode.ShouldBe(expectedStatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe((int)expectedStatusCode);
    }

    [Fact]
    public async Task DiscardRecord_InaccessibleRecord_ReturnsSameResponseAsMissingRecord()
    {
        _mockRecordService
            .DiscardDraftRecord(1, Arg.Any<CancellationToken>())
            .Returns(Result<DiscardRecordError>.Err(new DiscardRecordError.NotAllowed()));
        _mockRecordService
            .DiscardDraftRecord(2, Arg.Any<CancellationToken>())
            .Returns(Result<DiscardRecordError>.Err(new DiscardRecordError.RecordNotFound()));

        var inaccessibleResponse = await SendDiscardRequest(1);
        var missingResponse = await SendDiscardRequest(2);

        inaccessibleResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(inaccessibleResponse.StatusCode);

        var inaccessibleBody = (
            await inaccessibleResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        var missingBody = (
            await missingResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();

        inaccessibleBody.Remove("traceId");
        missingBody.Remove("traceId");
        JsonNode.DeepEquals(inaccessibleBody, missingBody).ShouldBeTrue();
    }

    private async Task<HttpResponseMessage> SendDiscardRequest(int recordId)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri($"records/{recordId}/discard", UriKind.Relative)
        );

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static readonly string[] _statusChangePaths = ["hold", "resume", "archive"];

    public static TheoryData<string> StatusChangePaths => new(_statusChangePaths);

    public static TheoryData<string, RecordStatusChangeAction> StatusChangeEndpoints =>
        new()
        {
            { "hold", RecordStatusChangeAction.PutOnHold },
            { "resume", RecordStatusChangeAction.Resume },
            { "archive", RecordStatusChangeAction.Archive },
        };

    [Theory]
    [MemberData(nameof(StatusChangeEndpoints))]
    public async Task ChangeRecordStatus_WhenSuccessful_PassesRequestToServiceAndReturnsOk(
        string endpoint,
        RecordStatusChangeAction change
    )
    {
        _mockRecordStatusService
            .ChangeStatus(
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<RecordStatusChangeAction>(),
                Arg.Any<ChangeRecordStatusCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<ChangeRecordStatusError>.Ok());

        var response = await SendStatusChangeRequest(
            endpoint,
            1,
            "?organisationId=4",
            new { reason = "Other", note = "A note" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockRecordStatusService
            .Received(1)
            .ChangeStatus(
                1,
                4,
                change,
                new ChangeRecordStatusCommand
                {
                    Reason = RecordStatusChangeReason.Other,
                    Note = "A note",
                },
                Arg.Any<CancellationToken>()
            );
    }

    public static TheoryData<
        string,
        ChangeRecordStatusError,
        HttpStatusCode,
        string?
    > ChangeRecordStatusErrors
    {
        get
        {
            var data = new TheoryData<string, ChangeRecordStatusError, HttpStatusCode, string?>();
            foreach (string endpoint in _statusChangePaths)
            {
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.NotFound(),
                    HttpStatusCode.NotFound,
                    null
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.NotAllowed(),
                    HttpStatusCode.NotFound,
                    null
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.CannotChangeStatus(),
                    HttpStatusCode.Forbidden,
                    null
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.InvalidReason(),
                    HttpStatusCode.BadRequest,
                    null
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.NoteRequired(),
                    HttpStatusCode.BadRequest,
                    null
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.TransitionNotPermitted(),
                    HttpStatusCode.Conflict,
                    "status_change_not_permitted"
                );
                data.Add(
                    endpoint,
                    new ChangeRecordStatusError.ConcurrencyError(),
                    HttpStatusCode.Conflict,
                    "record_changed"
                );
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ChangeRecordStatusErrors))]
    public async Task ChangeRecordStatus_WhenServiceReturnsError_ReturnsProblem(
        string endpoint,
        ChangeRecordStatusError error,
        HttpStatusCode expectedStatusCode,
        string? expectedCode
    )
    {
        MockStatusChangeResult(1, Result<ChangeRecordStatusError>.Err(error));

        var response = await SendStatusChangeRequest(endpoint, 1);

        response.StatusCode.ShouldBe(expectedStatusCode);
        JsonObject problem = (
            await response.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        problem["status"]!.GetValue<int>().ShouldBe((int)expectedStatusCode);
        problem["code"]?.GetValue<string>().ShouldBe(expectedCode);
    }

    [Theory]
    [MemberData(nameof(StatusChangePaths))]
    public async Task ChangeRecordStatus_WhenReasonIsInvalidForTheChange_ReturnsReasonError(
        string endpoint
    )
    {
        MockStatusChangeResult(
            1,
            Result<ChangeRecordStatusError>.Err(new ChangeRecordStatusError.InvalidReason())
        );

        var response = await SendStatusChangeRequest(endpoint, 1);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["Reason"]);
    }

    [Theory]
    [MemberData(nameof(StatusChangePaths))]
    public async Task ChangeRecordStatus_WhenNoteIsRequired_ReturnsNoteError(string endpoint)
    {
        MockStatusChangeResult(
            1,
            Result<ChangeRecordStatusError>.Err(new ChangeRecordStatusError.NoteRequired())
        );

        var response = await SendStatusChangeRequest(endpoint, 1);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldBe(["Note"]);
    }

    [Theory]
    [MemberData(nameof(StatusChangePaths))]
    public async Task ChangeRecordStatus_InaccessibleAndMissingRecords_ReturnIdenticalResponses(
        string endpoint
    )
    {
        MockStatusChangeResult(
            1,
            Result<ChangeRecordStatusError>.Err(new ChangeRecordStatusError.NotAllowed())
        );
        MockStatusChangeResult(
            2,
            Result<ChangeRecordStatusError>.Err(new ChangeRecordStatusError.NotFound())
        );

        var inaccessibleResponse = await SendStatusChangeRequest(endpoint, 1);
        var missingResponse = await SendStatusChangeRequest(endpoint, 2);

        inaccessibleResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(inaccessibleResponse.StatusCode);

        var inaccessibleBody = (
            await inaccessibleResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        var missingBody = (
            await missingResponse.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();

        inaccessibleBody.Remove("traceId");
        missingBody.Remove("traceId");
        JsonNode.DeepEquals(inaccessibleBody, missingBody).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(StatusChangePaths))]
    public async Task ChangeRecordStatus_WhenOrganisationIsNotSelected_ReturnsMismatchConflict(
        string endpoint
    )
    {
        _mockRecordStatusService
            .ChangeStatus(
                1,
                4,
                Arg.Any<RecordStatusChangeAction>(),
                Arg.Any<ChangeRecordStatusCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Result<ChangeRecordStatusError>>(_ =>
                throw new SelectedOrganisationMismatchException(4)
            );

        var response = await SendStatusChangeRequest(endpoint, 1);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        JsonObject problem = (
            await response.Content.ReadFromJsonAsync<JsonObject>(
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        problem["code"]!
            .GetValue<string>()
            .ShouldBe(nameof(AuthenticationFailCode.SelectedOrganisationMismatch));
        problem["organisationId"]!.GetValue<int>().ShouldBe(4);
    }

    public static TheoryData<string, string, string> InvalidStatusChangeRequests
    {
        get
        {
            var data = new TheoryData<string, string, string>();
            foreach (string endpoint in _statusChangePaths)
            {
                data.Add(endpoint, "?organisationId=4", "{}");
                data.Add(endpoint, "?organisationId=4", """{"reason":null}""");
                data.Add(endpoint, "?organisationId=4", """{"reason":"Banana"}""");
                data.Add(endpoint, "?organisationId=4", """{"reason":"Other","note":5}""");
                data.Add(endpoint, "?organisationId=4", "");
                data.Add(endpoint, "", """{"reason":"Other"}""");
                data.Add(endpoint, "?organisationId=abc", """{"reason":"Other"}""");
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(InvalidStatusChangeRequests))]
    public async Task ChangeRecordStatus_WhenRequestIsInvalid_ReturnsBadRequestWithoutCallingService(
        string endpoint,
        string query,
        string body
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri($"records/1/{endpoint}{query}", UriKind.Relative)
        )
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockRecordStatusService
            .DidNotReceiveWithAnyArgs()
            .ChangeStatus(
                default,
                default,
                default,
                default!,
                TestContext.Current.CancellationToken
            );
    }

    private void MockStatusChangeResult(int recordId, Result<ChangeRecordStatusError> result) =>
        _mockRecordStatusService
            .ChangeStatus(
                recordId,
                4,
                Arg.Any<RecordStatusChangeAction>(),
                Arg.Any<ChangeRecordStatusCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);

    private async Task<HttpResponseMessage> SendStatusChangeRequest(
        string endpoint,
        int recordId,
        string query = "?organisationId=4",
        object? body = null
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri($"records/{recordId}/{endpoint}{query}", UriKind.Relative)
        )
        {
            Content = JsonContent.Create(body ?? new { reason = "Other" }),
        };

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?organisationId=4")]
    [InlineData("?organisationId=4&recordType=")]
    [InlineData("?organisationId=4&recordType=Banana")]
    [InlineData("?organisationId=4&recordType=5")]
    [InlineData("?recordType=Medicine")]
    [InlineData("?recordType=Medicine&organisationId=")]
    [InlineData("?recordType=Medicine&organisationId=abc")]
    public async Task GetRecordEndpoints_ReturnBadRequest_WhenRecordTypeOrOrganisationMissingOrInvalid(
        string query
    )
    {
        foreach (string path in new[] { "/records/1", "/records/1/overview" })
        {
            var response = await _client.GetAsync(
                new Uri($"{path}{query}", UriKind.Relative),
                TestContext.Current.CancellationToken
            );

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        await _mockRecordViewService
            .DidNotReceiveWithAnyArgs()
            .GetRecordDetail(default, default, default, TestContext.Current.CancellationToken);
        await _mockRecordViewService
            .DidNotReceiveWithAnyArgs()
            .GetRecordOverview(default, default, default, TestContext.Current.CancellationToken);
    }

    private static Uri AppendQueryParams(string url, GetRecordsQueryDto query)
    {
        var queryParams = new List<string>
        {
            $"page={query.Page}",
            $"pageSize={query.PageSize}",
            $"sortBy={Uri.EscapeDataString(query.SortBy.ToString())}",
            $"sortDirection={Uri.EscapeDataString(query.SortDirection.ToString())}",
        };

        foreach (var status in query.DisplayStatus)
            queryParams.Add($"displayStatus={Uri.EscapeDataString(status.ToString())}");

        foreach (var type in query.RecordType)
            queryParams.Add($"recordType={Uri.EscapeDataString(type.ToString())}");

        foreach (var status in query.UpdateStatus)
            queryParams.Add($"updateStatus={Uri.EscapeDataString(status.ToString())}");

        if (!string.IsNullOrWhiteSpace(query.Search))
            queryParams.Add($"search={Uri.EscapeDataString(query.Search)}");

        var separator = url.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        return new Uri(
            $"{url}{separator}{string.Join("&", queryParams)}",
            UriKind.RelativeOrAbsolute
        );
    }

    private static GetRecordsQueryDto CreateQuery() =>
        new()
        {
            Page = 1,
            PageSize = 20,
            SortBy = GetRecordsQuerySortValue.Id,
            SortDirection = SortDirection.Ascending,
        };

    private static PaginatedResponseDto<RecordListItemDto> CreatePaginatedResponse() =>
        new()
        {
            Items =
            [
                new RecordListItemDto
                {
                    Id = 1,
                    RecordType = RecordType.Medicine,
                    RecordStatus = RecordStatus.Published,
                    DisplayStatus = RecordDisplayStatus.Draft,
                    Title = "Test Record",
                    CompanyCode = "ABC-123",
                    ReviewedAt = null,
                },
            ],
            TotalCount = 1,
            Page = 1,
            PageSize = 20,
        };

    private static void ShouldBeEquivalentTo(
        PaginatedResponseDto<RecordListItemDto> expected,
        PaginatedResponseDto<RecordListItemDto> actual
    )
    {
        actual.TotalCount.ShouldBe(expected.TotalCount);
        actual.Page.ShouldBe(expected.Page);
        actual.PageSize.ShouldBe(expected.PageSize);
        actual.Items.Count.ShouldBe(expected.Items.Count);
        foreach (var (expectedItem, actualItem) in expected.Items.Zip(actual.Items))
        {
            actualItem.Id.ShouldBe(expectedItem.Id);
            actualItem.RecordType.ShouldBe(expectedItem.RecordType);
            actualItem.RecordStatus.ShouldBe(expectedItem.RecordStatus);
            actualItem.Title.ShouldBe(expectedItem.Title);
            actualItem.CompanyCode.ShouldBe(expectedItem.CompanyCode);
            actualItem.ReviewedAt.ShouldBe(expectedItem.ReviewedAt);
        }
    }

    private sealed class GetRecordsQueryDtoFaker : Faker<GetRecordsQueryDto>
    {
        public GetRecordsQueryDtoFaker()
        {
            RuleFor(x => x.Page, f => f.Random.Int(1, 10));
            RuleFor(x => x.PageSize, f => f.Random.Int(1, 100));
            RuleFor(x => x.SortBy, f => f.PickRandom<GetRecordsQuerySortValue>());
            RuleFor(x => x.SortDirection, f => f.PickRandom<SortDirection>());
            RuleFor(
                x => x.DisplayStatus,
                f => f.Make(f.Random.Int(0, 3), () => f.PickRandom<RecordDisplayStatus>())
            );
            RuleFor(
                x => x.RecordType,
                f => f.Make(f.Random.Int(0, 3), () => f.PickRandom<RecordType>())
            );
            RuleFor(
                x => x.UpdateStatus,
                f =>
                    f.Random.Bool(0.5f)
                        ? [f.PickRandom<UpdateStatus>()]
                        : Array.Empty<UpdateStatus>()
            );
            RuleFor(x => x.Search, f => f.Random.Bool(0.5f) ? f.Lorem.Word() : null);
        }
    }

    private Task<HttpResponseMessage> SendCreateRecordRequest(CreateRecordCommand? command = null)
    {
        command ??= _createRecordCommandFaker.Generate();
        return _client.PostAsJsonAsync(
            new Uri("/records", UriKind.Relative),
            command,
            TestContext.Current.CancellationToken
        );
    }
}
