using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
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
using GetReviewResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Records.Dtos.QaReviewDto,
    UKPS.Api.Application.Records.Errors.QaReviewError
>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class QaReviewControllerTests
    : IClassFixture<WebApplicationFactory<Program>>,
        IAsyncDisposable
{
    private readonly IQaReviewService _mockQaReviewService = Substitute.For<IQaReviewService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public QaReviewControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IQaReviewService>();
                services.AddSingleton(_mockQaReviewService);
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

    public static TheoryData<QaReviewError, HttpStatusCode> DecideErrors =>
        new()
        {
            { new QaReviewError.NotAllowed(), HttpStatusCode.NotFound },
            { new QaReviewError.NotFound(), HttpStatusCode.NotFound },
            { new QaReviewError.InvalidDecision(), HttpStatusCode.BadRequest },
            { new QaReviewError.DetailsRequired(), HttpStatusCode.BadRequest },
            { new QaReviewError.NotInQaReview(), HttpStatusCode.Conflict },
            { new QaReviewError.ConcurrencyError(), HttpStatusCode.Conflict },
        };

    [Fact]
    public async Task GetQaReview_ReturnsOk_WithTheReview()
    {
        _mockQaReviewService
            .GetReview(7, Arg.Any<CancellationToken>())
            .Returns(
                GetReviewResult.Ok(
                    new QaReviewDto
                    {
                        RecordId = 7,
                        OrganisationName = "Zeezapin Direct",
                        CompanyCode = "ABC1",
                        QaRecordType = QaRecordType.Updated,
                        Sections = [],
                        Changes = [],
                    }
                )
            );

        var response = await _client.GetAsync(
            new Uri("/records/7/qa-review", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<QaReviewDto>(
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
        content.ShouldNotBeNull();
        content.RecordId.ShouldBe(7);
        content.OrganisationName.ShouldBe("Zeezapin Direct");
        content.CompanyCode.ShouldBe("ABC1");
        content.QaRecordType.ShouldBe(QaRecordType.Updated);
        content.Sections.ShouldBeEmpty();
    }

    [Fact]
    public async Task GetQaReview_InaccessibleRecord_ReturnsSameResponseAsMissingRecord()
    {
        _mockQaReviewService
            .GetReview(1, Arg.Any<CancellationToken>())
            .Returns(GetReviewResult.Err(new QaReviewError.NotAllowed()));
        _mockQaReviewService
            .GetReview(2, Arg.Any<CancellationToken>())
            .Returns(GetReviewResult.Err(new QaReviewError.NotFound()));

        var inaccessibleResponse = await _client.GetAsync(
            new Uri("/records/1/qa-review", UriKind.Relative),
            TestContext.Current.CancellationToken
        );
        var missingResponse = await _client.GetAsync(
            new Uri("/records/2/qa-review", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        inaccessibleResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingResponse.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var inaccessible = await inaccessibleResponse.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        var missing = await missingResponse.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        inaccessible.ShouldNotBeNull();
        missing.ShouldNotBeNull();
        inaccessible.Title.ShouldBe(missing.Title);
        inaccessible.Detail.ShouldBe(missing.Detail);
    }

    [Fact]
    public async Task GetQaReview_ReturnsConflict_WhenNotInQaReview()
    {
        _mockQaReviewService
            .GetReview(7, Arg.Any<CancellationToken>())
            .Returns(GetReviewResult.Err(new QaReviewError.NotInQaReview()));

        var response = await _client.GetAsync(
            new Uri("/records/7/qa-review", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task DecideQaReview_ReturnsNoContent_AndPassesTheDecisionToTheService()
    {
        _mockQaReviewService
            .Decide(7, Arg.Any<QaReviewDecisionDto>(), Arg.Any<CancellationToken>())
            .Returns(Result<QaReviewError>.Ok());

        var response = await SendDecideRequest(
            7,
            new { decision = "ApproveWithChanges", details = "Fix the brand name" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        await _mockQaReviewService
            .Received(1)
            .Decide(
                7,
                Arg.Is<QaReviewDecisionDto>(decision =>
                    decision.Decision == QaDecision.ApproveWithChanges
                    && string.Equals(
                        decision.Details,
                        "Fix the brand name",
                        StringComparison.Ordinal
                    )
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [MemberData(nameof(DecideErrors))]
    public async Task DecideQaReview_WhenServiceReturnsError_ReturnsProblem(
        QaReviewError error,
        HttpStatusCode expectedStatusCode
    )
    {
        _mockQaReviewService
            .Decide(7, Arg.Any<QaReviewDecisionDto>(), Arg.Any<CancellationToken>())
            .Returns(Result<QaReviewError>.Err(error));

        var response = await SendDecideRequest(7, new { decision = "Reject", details = "Why" });

        response.StatusCode.ShouldBe(expectedStatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Status.ShouldBe((int)expectedStatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"decision":null}""")]
    [InlineData("""{"decision":"Banana"}""")]
    [InlineData("""{"decision":"Reject","details":5}""")]
    public async Task DecideQaReview_WhenRequestIsInvalid_ReturnsBadRequestWithoutCallingService(
        string body
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri("/records/7/qa-review", UriKind.Relative)
        )
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json"),
        };

        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockQaReviewService
            .DidNotReceiveWithAnyArgs()
            .Decide(default, default!, TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> SendDecideRequest(int recordId, object body)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            new Uri($"/records/{recordId}/qa-review", UriKind.Relative)
        )
        {
            Content = JsonContent.Create(body),
        };

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
