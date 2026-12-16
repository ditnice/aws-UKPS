using System.Globalization;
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
    private const string AllRecordsUrl = "/records";
    private static readonly Uri _allRecordsUri = new(AllRecordsUrl, UriKind.Relative);
    private const string SearchTerm = "zee";
    private const int RequestedPage = 2;
    private const int RequestedPageSize = 5;
    private static readonly DateTime _lastUpdatedAt = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
    private static readonly AllRecordsItemDto _record = new()
    {
        Id = 7,
        OrganisationName = "Zeezapin Direct",
        Indication = "Cystic fibrosis",
        GenericNames = ["Nirmatrelvir", "Ritonavir"],
        UkLicenceDate = "2026-Q4",
        LastUpdatedAt = _lastUpdatedAt,
        DisplayStatus = RecordDisplayStatus.OnHold,
        IsOnWatchlist = true,
        ContactEmail = "contact@example.com",
    };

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
                        Items = [_record],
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
        item.Id.ShouldBe(_record.Id);
        item.OrganisationName.ShouldBe(_record.OrganisationName);
        item.Indication.ShouldBe(_record.Indication);
        item.GenericNames.ShouldBe(_record.GenericNames);
        item.UkLicenceDate.ShouldBe(_record.UkLicenceDate);
        item.LastUpdatedAt.ShouldBe(_record.LastUpdatedAt);
        item.DisplayStatus.ShouldBe(_record.DisplayStatus);
        item.IsOnWatchlist.ShouldBe(_record.IsOnWatchlist);
        item.ContactEmail.ShouldBe(_record.ContactEmail);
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
                        Page = RequestedPage,
                        PageSize = RequestedPageSize,
                    }
                )
            );

        var response = await _client.GetAsync(
            new Uri(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{AllRecordsUrl}?Search={SearchTerm}"
                        + $"&DisplayStatus={RecordDisplayStatus.Published}"
                        + $"&DisplayStatus={RecordDisplayStatus.Archived}"
                        + $"&LastUpdated={LastUpdatedPeriod.LastMonth}"
                        + $"&Watchlist={WatchlistFilter.OnWatchlist}"
                        + $"&Page={RequestedPage}&PageSize={RequestedPageSize}"
                        + $"&SortBy={GetAllRecordsSortValue.Company}"
                        + $"&SortDirection={SortDirection.Ascending}"
                ),
                UriKind.Relative
            ),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockAllRecordsService
            .Received(1)
            .GetAllRecords(
                Arg.Is<GetAllRecordsQueryDto>(query =>
                    string.Equals(query.Search, SearchTerm, StringComparison.Ordinal)
                    && query.DisplayStatus.Contains(RecordDisplayStatus.Published)
                    && query.DisplayStatus.Contains(RecordDisplayStatus.Archived)
                    && query.LastUpdated == LastUpdatedPeriod.LastMonth
                    && query.Watchlist.Contains(WatchlistFilter.OnWatchlist)
                    && query.Page == RequestedPage
                    && query.PageSize == RequestedPageSize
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
