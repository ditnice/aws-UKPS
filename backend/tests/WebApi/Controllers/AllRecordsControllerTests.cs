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
using AllRecordsResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Common.PaginatedResponseDto<UKPS.Api.Application.Records.Dtos.AllRecordsItemDto>,
    UKPS.Api.Application.Records.Errors.GetAllRecordsError
>;
using SortDirection = UKPS.Api.Application.Common.SortDirection;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class AllRecordsControllerTests
    : IClassFixture<WebApplicationFactory<Program>>,
        IAsyncDisposable
{
    private const string AllRecordsUrl = "/records/all";
    private static readonly Uri _allRecordsUri = new(AllRecordsUrl, UriKind.Relative);
    private static readonly DateTime _lastUpdatedAt = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private readonly IAllRecordsService _mockAllRecordsService =
        Substitute.For<IAllRecordsService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public AllRecordsControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IAllRecordsService>();
                services.AddSingleton(_mockAllRecordsService);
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
    public async Task GetAllRecords_ReturnsOk_WithTheRecords()
    {
        _mockAllRecordsService
            .GetAllRecords(Arg.Any<GetAllRecordsQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                AllRecordsResult.Ok(
                    new PaginatedResponseDto<AllRecordsItemDto>
                    {
                        Items =
                        [
                            new AllRecordsItemDto
                            {
                                Id = 7,
                                OrganisationName = "Zeezapin Direct",
                                Indication = "Cystic fibrosis",
                                GenericNames = ["Nirmatrelvir", "Ritonavir"],
                                UkLicenceDate = "2026-Q4",
                                LastUpdatedAt = _lastUpdatedAt,
                                DisplayStatus = RecordDisplayStatus.OnHold,
                                IsOnWatchlist = true,
                            },
                        ],
                        TotalCount = 1,
                        Page = 1,
                        PageSize = 20,
                    }
                )
            );

        var response = await _client.GetAsync(
            _allRecordsUri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<
            PaginatedResponseDto<AllRecordsItemDto>
        >(TestJsonOptions.Default, TestContext.Current.CancellationToken);
        content.ShouldNotBeNull();
        content.TotalCount.ShouldBe(1);
        AllRecordsItemDto item = content.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(7);
        item.OrganisationName.ShouldBe("Zeezapin Direct");
        item.Indication.ShouldBe("Cystic fibrosis");
        item.GenericNames.ShouldBe(["Nirmatrelvir", "Ritonavir"]);
        item.UkLicenceDate.ShouldBe("2026-Q4");
        item.LastUpdatedAt.ShouldBe(_lastUpdatedAt);
        item.DisplayStatus.ShouldBe(RecordDisplayStatus.OnHold);
        item.IsOnWatchlist.ShouldBeTrue();
    }

    [Fact]
    public async Task GetAllRecords_ReturnsForbidden_WhenNotAllowed()
    {
        _mockAllRecordsService
            .GetAllRecords(Arg.Any<GetAllRecordsQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(AllRecordsResult.Err(new GetAllRecordsError.NotAllowed()));

        var response = await _client.GetAsync(
            _allRecordsUri,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetAllRecords_PassesQueryValuesToService()
    {
        _mockAllRecordsService
            .GetAllRecords(Arg.Any<GetAllRecordsQueryDto>(), Arg.Any<CancellationToken>())
            .Returns(
                AllRecordsResult.Ok(
                    new PaginatedResponseDto<AllRecordsItemDto>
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
                $"{AllRecordsUrl}?Search=zee&DisplayStatus=Published&DisplayStatus=Archived"
                    + "&LastUpdated=LastMonth&Watchlist=OnWatchlist"
                    + "&Page=2&PageSize=5&SortBy=Company&SortDirection=Ascending",
                UriKind.Relative
            ),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockAllRecordsService
            .Received(1)
            .GetAllRecords(
                Arg.Is<GetAllRecordsQueryDto>(query =>
                    string.Equals(query.Search, "zee", StringComparison.Ordinal)
                    && query.DisplayStatus.Contains(RecordDisplayStatus.Published)
                    && query.DisplayStatus.Contains(RecordDisplayStatus.Archived)
                    && query.LastUpdated.Contains(LastUpdatedPeriod.LastMonth)
                    && query.Watchlist.Contains(WatchlistFilter.OnWatchlist)
                    && query.Page == 2
                    && query.PageSize == 5
                    && query.SortBy == GetAllRecordsSortValue.Company
                    && query.SortDirection == SortDirection.Ascending
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AddToWatchlist_ReturnsNoContent_AndPassesTheRecordIdToTheService()
    {
        _mockAllRecordsService
            .AddToWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Ok());

        var response = await _client.PutAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            content: null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _mockAllRecordsService.Received(1).AddToWatchlist(7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddToWatchlist_ReturnsForbidden_WhenNotAllowed()
    {
        _mockAllRecordsService
            .AddToWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.NotAllowed()));

        var response = await _client.PutAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            content: null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task AddToWatchlist_ReturnsNotFound_WhenTheRecordIsNotFound()
    {
        _mockAllRecordsService
            .AddToWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.RecordNotFound()));

        var response = await _client.PutAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            content: null,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task RemoveFromWatchlist_ReturnsNoContent_AndPassesTheRecordIdToTheService()
    {
        _mockAllRecordsService
            .RemoveFromWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Ok());

        var response = await _client.DeleteAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _mockAllRecordsService
            .Received(1)
            .RemoveFromWatchlist(7, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RemoveFromWatchlist_ReturnsForbidden_WhenNotAllowed()
    {
        _mockAllRecordsService
            .RemoveFromWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.NotAllowed()));

        var response = await _client.DeleteAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task RemoveFromWatchlist_ReturnsNotFound_WhenTheRecordIsNotFound()
    {
        _mockAllRecordsService
            .RemoveFromWatchlist(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateWatchlistError>.Err(new UpdateWatchlistError.RecordNotFound()));

        var response = await _client.DeleteAsync(
            new Uri("/records/7/watchlist", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
