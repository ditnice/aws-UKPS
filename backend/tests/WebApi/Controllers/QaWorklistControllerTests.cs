using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Records.Dtos;
using UKPS.Api.Application.Records.Errors;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.InternalServices.Authentication;
using QaWorklistResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Records.Dtos.QaWorklistItemDto>,
    UKPS.Api.Application.Records.Errors.GetQaWorklistError
>;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class QaWorklistControllerTests
    : IClassFixture<WebApplicationFactory<Program>>,
        IAsyncDisposable
{
    private const string QaWorklistUrl = "/records/qa-worklist";
    private static readonly Uri _qaWorklistUri = new(QaWorklistUrl, UriKind.Relative);
    private static readonly DateTime _submittedToQaAt = new(
        2026,
        11,
        27,
        12,
        0,
        0,
        DateTimeKind.Utc
    );

    private readonly IQaWorklistService _mockQaWorklistService =
        Substitute.For<IQaWorklistService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public QaWorklistControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IQaWorklistService>();
                services.AddSingleton(_mockQaWorklistService);
            });
            builder.ConfigureNoDatabase();
            builder.UseSetting("AWS:LoadSecrets", $"{false}");
            builder.UseSetting(
                $"{DevAuthenticationOptions.SectionName}:{nameof(DevAuthenticationOptions.IsEnabled)}",
                $"{true}"
            );
        });
        _client = _factory.CreateClient();
    }

    // Each test builds its own host, so it is disposed straight away rather than with the class
    // fixture, which would hold every host's file watchers open until the class finishes.
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task GetQaWorklist_ReturnsOk_WithTheWorklist()
    {
        _mockQaWorklistService
            .GetQaWorklist(Arg.Any<GetQaWorklistQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                QaWorklistResult.Ok(
                    new PaginatedResponseDto<QaWorklistItemDto>
                    {
                        Items =
                        [
                            new QaWorklistItemDto
                            {
                                Id = 7,
                                OrganisationName = "Zeezapin Direct",
                                GenericNames = ["Nirmatrelvir", "Ritonavir"],
                                SubmittedToQaAt = _submittedToQaAt,
                                QaRecordType = QaRecordType.Updated,
                            },
                        ],
                        TotalCount = 1,
                        Page = 1,
                        PageSize = 20,
                    }
                )
            );

        var response = await _client.GetAsync(
            _qaWorklistUri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<
            PaginatedResponseDto<QaWorklistItemDto>
        >(TestJsonOptions.Default, TestContext.Current.CancellationToken);
        content.ShouldNotBeNull();
        content.TotalCount.ShouldBe(1);
        QaWorklistItemDto item = content.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(7);
        item.OrganisationName.ShouldBe("Zeezapin Direct");
        item.GenericNames.ShouldBe(["Nirmatrelvir", "Ritonavir"]);
        item.SubmittedToQaAt.ShouldBe(_submittedToQaAt);
        item.QaRecordType.ShouldBe(QaRecordType.Updated);
    }

    [Fact]
    public async Task GetQaWorklist_ReturnsForbidden_WhenNotAllowed()
    {
        _mockQaWorklistService
            .GetQaWorklist(Arg.Any<GetQaWorklistQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(QaWorklistResult.Err(new GetQaWorklistError.NotAllowed()));

        var response = await _client.GetAsync(
            _qaWorklistUri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetQaWorklist_PassesQueryValuesToService()
    {
        _mockQaWorklistService
            .GetQaWorklist(Arg.Any<GetQaWorklistQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                QaWorklistResult.Ok(
                    new PaginatedResponseDto<QaWorklistItemDto>
                    {
                        Items = [],
                        TotalCount = 0,
                        Page = 2,
                        PageSize = 5,
                    }
                )
            );

        var response = await _client.GetAsync(
            new Uri(
                $"{QaWorklistUrl}?Search=zee&QaRecordType=New&QaRecordType=Updated&Page=2&PageSize=5"
                    + "&SortBy=GenericNames&SortDirection=Ascending",
                UriKind.Relative
            ),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockQaWorklistService
            .Received(1)
            .GetQaWorklist(
                Arg.Is<GetQaWorklistQueryDto>(query =>
                    string.Equals(query.Search, "zee", StringComparison.Ordinal)
                    && query.QaRecordType.Contains(QaRecordType.New)
                    && query.QaRecordType.Contains(QaRecordType.Updated)
                    && query.Page == 2
                    && query.PageSize == 5
                    && query.SortBy == GetQaWorklistSortValue.GenericNames
                    && query.SortDirection == SortDirection.Ascending
                ),
                Arg.Any<CancellationToken>()
            );
    }
}
