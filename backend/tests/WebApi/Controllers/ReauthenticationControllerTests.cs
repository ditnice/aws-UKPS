using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.Controllers;
using UKPS.Api.WebApi.InternalServices.Authentication;
using CompleteReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.StepUpTokenDto,
    UKPS.Api.Application.Authentication.Errors.CompleteReauthenticationError
>;
using StartReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.ReauthenticationChallengeDto,
    UKPS.Api.Application.Authentication.Errors.StartReauthenticationError
>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class ReauthenticationControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string StartPath = "/reauthenticate";
    private const string VerifyPath = "/reauthenticate/verify";
    private const string StepUpTokenPath = "/reauthenticate/step-up-token";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly IReauthenticationService _mockedService =
        Substitute.For<IReauthenticationService>();
    private readonly HttpClient _client;

    private readonly StartReauthenticationCommand _startCommand = new() { Password = "password" };
    private readonly CompleteReauthenticationCommand _completeCommand = new()
    {
        AuthenticationSession = "session",
        Code = "123456",
        ChallengeType = UkpsChallengeType.MultiFactorAuthenticationRequired,
    };

    public ReauthenticationControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
        _client = CreateClient(devAuthenticationEnabled: true);
    }

    [Fact]
    public async Task Start_WhenChallengeIssued_ShouldReturn200WithChallenge()
    {
        var challenge = new ReauthenticationChallengeDto
        {
            ChallengeType = UkpsChallengeType.SmsMultiFactorAuthenticationRequired,
            AuthenticationSession = "session",
            AlternativeMfaMethods =
            [
                MfaMethod.AuthenticatorApp,
                new AuthenticationAction.AccountRecoveryResetMfaAction(),
            ],
        };
        MockStart(StartReauthenticationResult.Ok(challenge));

        var response = await Post(StartPath, _startCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = (
            await response.Content.ReadFromJsonAsync<ReauthenticationChallengeDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            )
        ).ShouldNotBeNull();
        body.ShouldBe(challenge with { AlternativeMfaMethods = body.AlternativeMfaMethods });
        body.AlternativeMfaMethods.ShouldBe(challenge.AlternativeMfaMethods);
        await _mockedService.Received(1).Start(_startCommand, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_WhenPasswordIncorrect_ShouldReturn400OnPasswordField()
    {
        MockStart(
            StartReauthenticationResult.Err(new StartReauthenticationError.IncorrectPassword())
        );

        var response = await Post(StartPath, _startCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem!.Errors.ShouldContainKey(nameof(StartReauthenticationCommand.Password));
    }

    [Fact]
    public async Task Start_WhenMfaNotConfigured_ShouldReturn403()
    {
        MockStart(
            StartReauthenticationResult.Err(
                new StartReauthenticationError.MultiFactorAuthenticationNotConfigured()
            )
        );

        var response = await Post(StartPath, _startCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Start_WhenThrottled_ShouldReturn429()
    {
        MockStart(
            StartReauthenticationResult.Err(new StartReauthenticationError.TooManyRequests())
        );

        var response = await Post(StartPath, _startCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Complete_WhenCodeValid_ShouldReturn200WithStepUpToken()
    {
        var token = new StepUpTokenDto
        {
            StepUpToken = "token",
            ExpiresAt = new DateTimeOffset(2026, 12, 3, 12, 5, 0, TimeSpan.Zero),
        };
        MockComplete(CompleteReauthenticationResult.Ok(token));

        var response = await Post(VerifyPath, _completeCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (
            await response.Content.ReadFromJsonAsync<StepUpTokenDto>(
                TestContext.Current.CancellationToken
            )
        ).ShouldBe(token);
        await _mockedService.Received(1).Complete(_completeCommand, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Complete_WhenCodeInvalid_ShouldReturn400OnCodeField()
    {
        MockComplete(
            CompleteReauthenticationResult.Err(new CompleteReauthenticationError.InvalidCode())
        );

        var response = await Post(VerifyPath, _completeCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem!.Errors.ShouldContainKey(nameof(CompleteReauthenticationCommand.Code));
    }

    [Fact]
    public async Task Complete_WhenThrottled_ShouldReturn429()
    {
        MockComplete(
            CompleteReauthenticationResult.Err(new CompleteReauthenticationError.TooManyRequests())
        );

        var response = await Post(VerifyPath, _completeCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(StartPath)]
    [InlineData(VerifyPath)]
    public async Task Endpoints_WhenNotAuthenticated_ShouldReturn401AndNotCallService(string path)
    {
        HttpClient client = CreateClient(devAuthenticationEnabled: false);
        object body = string.Equals(path, StartPath, StringComparison.Ordinal)
            ? _startCommand
            : _completeCommand;

        var response = await client.PostAsJsonAsync(
            new Uri(path, UriKind.Relative),
            body,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockedService
            .DidNotReceive()
            .Start(Arg.Any<StartReauthenticationCommand>(), Arg.Any<CancellationToken>());
        await _mockedService
            .DidNotReceive()
            .Complete(Arg.Any<CompleteReauthenticationCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ValidateStepUpToken_WhenValid_ShouldReturn204()
    {
        _mockedService.IsStepUpTokenValid("token", Arg.Any<CancellationToken>()).Returns(true);

        var response = await GetStepUpToken(_client, "token");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("token")]
    public async Task ValidateStepUpToken_WhenMissingOrInvalid_ShouldReturn403(string? token)
    {
        _mockedService
            .IsStepUpTokenValid(Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var response = await GetStepUpToken(_client, token);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem!.Type.ShouldBe(ReauthenticationController.ReauthenticationRequiredProblemType);
        await _mockedService.Received(1).IsStepUpTokenValid(token, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ValidateStepUpToken_WhenNotAuthenticated_ShouldReturn401AndNotCallService()
    {
        var response = await GetStepUpToken(CreateClient(devAuthenticationEnabled: false), "token");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockedService
            .DidNotReceive()
            .IsStepUpTokenValid(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    private static async Task<HttpResponseMessage> GetStepUpToken(HttpClient client, string? token)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(StepUpTokenPath, UriKind.Relative)
        );
        if (token is not null)
        {
            request.Headers.Add(ReauthenticationController.StepUpTokenHeader, token);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private HttpClient CreateClient(bool devAuthenticationEnabled)
    {
        return _factory
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IReauthenticationService>();
                    services.AddSingleton(_mockedService);
                });
                builder.ConfigureNoDatabase();
                builder.UseSetting("AWS:LoadSecrets", $"{false}");
                builder.UseSetting(
                    $"{DevAuthenticationOptions.SectionName}:{nameof(DevAuthenticationOptions.IsEnabled)}",
                    $"{devAuthenticationEnabled}"
                );
            })
            .CreateClient();
    }

    private void MockStart(StartReauthenticationResult result) =>
        _mockedService
            .Start(Arg.Any<StartReauthenticationCommand>(), Arg.Any<CancellationToken>())
            .Returns(result);

    private void MockComplete(CompleteReauthenticationResult result) =>
        _mockedService
            .Complete(Arg.Any<CompleteReauthenticationCommand>(), Arg.Any<CancellationToken>())
            .Returns(result);

    private Task<HttpResponseMessage> Post<T>(string path, T body) =>
        _client.PostAsJsonAsync(
            new Uri(path, UriKind.Relative),
            body,
            TestJsonOptions.Default,
            TestContext.Current.CancellationToken
        );
}
