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
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.WebApi.Controllers;
using UKPS.Api.WebApi.InternalServices.Authentication;
using ChangePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.ChangePasswordError>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class PasswordControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string ChangePasswordPath = "/password/change";
    private const string AccessToken = "access-token";
    private const string StepUpToken = "the-token";

    private readonly WebApplicationFactory<Program> _factory;
    private readonly IIdentityAdministrationService _mockedIdentityAdministrationService =
        Substitute.For<IIdentityAdministrationService>();
    private readonly HttpClient _client;

    private readonly ChangePasswordCommand _validCommand = new()
    {
        CurrentPassword = "current-password",
        NewPassword = "9U26=e6p9g[R",
    };

    public PasswordControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _factory = factory;
        _client = CreateClient(devAuthenticationEnabled: true);
    }

    [Fact]
    public async Task ChangePassword_WhenSuccess_ShouldReturn200AndPassAccessTokenAndCommandToService()
    {
        MockChangePassword(ChangePasswordResult.Ok());

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedIdentityAdministrationService
            .Received(1)
            .ChangePassword(AccessToken, _validCommand, StepUpToken, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_WhenSuccess_ShouldClearAuthenticationCookies()
    {
        MockChangePassword(ChangePasswordResult.Ok());

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        string[] cookies = response.Headers.GetValues("Set-Cookie").ToArray();
        cookies.ShouldContain(c => c.StartsWith("access_token=;", StringComparison.Ordinal));
        cookies.ShouldContain(c =>
            c.StartsWith("refresh_token=;", StringComparison.Ordinal)
            && c.Contains("path=/auth", StringComparison.OrdinalIgnoreCase)
        );
        cookies.ShouldContain(c => c.StartsWith("csrf_token=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ChangePassword_WhenServiceReturnsError_ShouldNotClearAuthenticationCookies()
    {
        MockChangePassword(
            ChangePasswordResult.Err(new ChangePasswordError.IncorrectCurrentPassword())
        );

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    public static TheoryData<ChangePasswordError, string> ValidationErrors =>
        new()
        {
            {
                new ChangePasswordError.IncorrectCurrentPassword(),
                nameof(ChangePasswordCommand.CurrentPassword)
            },
            {
                new ChangePasswordError.InvalidPassword(),
                nameof(ChangePasswordCommand.NewPassword)
            },
            {
                new ChangePasswordError.HistoryPolicyViolation(),
                nameof(ChangePasswordCommand.NewPassword)
            },
        };

    [Theory]
    [MemberData(nameof(ValidationErrors))]
    public async Task ChangePassword_WhenServiceReturnsValidationError_ShouldReturn400ForField(
        ChangePasswordError error,
        string expectedField
    )
    {
        MockChangePassword(ChangePasswordResult.Err(error));

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldContain(expectedField);
    }

    [Fact]
    public async Task ChangePassword_WhenTooManyRequests_ShouldReturn429()
    {
        MockChangePassword(ChangePasswordResult.Err(new ChangePasswordError.TooManyRequests()));

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(StepUpToken)]
    public async Task ChangePassword_ShouldPassTheStepUpTokenHeaderToTheService(string? stepUpToken)
    {
        MockChangePassword(ChangePasswordResult.Ok());

        _ = await SendChangePasswordRequest(_validCommand, stepUpToken);

        await _mockedIdentityAdministrationService
            .Received(1)
            .ChangePassword(AccessToken, _validCommand, stepUpToken, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangePassword_WhenReauthenticationRequired_ShouldReturn403AndKeepAuthenticationCookies()
    {
        MockChangePassword(
            ChangePasswordResult.Err(new ChangePasswordError.ReauthenticationRequired())
        );

        var response = await SendChangePasswordRequest(_validCommand);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem
            .ShouldNotBeNull()
            .Type.ShouldBe(ReauthenticationController.ReauthenticationRequiredProblemType);
    }

    [Fact]
    public async Task ChangePassword_WhenNewPasswordTooShort_ShouldReturn400AndNotCallService()
    {
        var response = await SendChangePasswordRequest(
            _validCommand with
            {
                NewPassword = "short",
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockedIdentityAdministrationService
            .DidNotReceive()
            .ChangePassword(
                Arg.Any<string>(),
                Arg.Any<ChangePasswordCommand>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordTooLong_ShouldReturn400AndNotCallService()
    {
        var response = await SendChangePasswordRequest(
            _validCommand with
            {
                CurrentPassword = new string('a', 257),
            }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Errors.Keys.ShouldContain(nameof(ChangePasswordCommand.CurrentPassword));
        await _mockedIdentityAdministrationService
            .DidNotReceive()
            .ChangePassword(
                Arg.Any<string>(),
                Arg.Any<ChangePasswordCommand>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ChangePassword_WhenNotAuthenticated_ShouldReturn401AndNotCallService()
    {
        HttpClient client = CreateClient(devAuthenticationEnabled: false);

        var response = await client.PostAsJsonAsync(
            new Uri(ChangePasswordPath, UriKind.Relative),
            _validCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockedIdentityAdministrationService
            .DidNotReceive()
            .ChangePassword(
                Arg.Any<string>(),
                Arg.Any<ChangePasswordCommand>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    private HttpClient CreateClient(bool devAuthenticationEnabled)
    {
        var accessTokenProviderMock = Substitute.For<IAccessTokenProvider>();
        accessTokenProviderMock.GetAccessTokenAsync().Returns(AccessToken);

        return _factory
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IIdentityAdministrationService>();
                    services.AddSingleton(_mockedIdentityAdministrationService);
                    services.AddSingleton(_ => accessTokenProviderMock);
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

    private void MockChangePassword(ChangePasswordResult result)
    {
        _mockedIdentityAdministrationService
            .ChangePassword(
                Arg.Any<string>(),
                Arg.Any<ChangePasswordCommand>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);
    }

    private async Task<HttpResponseMessage> SendChangePasswordRequest(
        ChangePasswordCommand command,
        string? stepUpToken = StepUpToken
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri(ChangePasswordPath, UriKind.Relative)
        )
        {
            Content = JsonContent.Create(command),
        };
        if (stepUpToken is not null)
        {
            request.Headers.Add(ReauthenticationController.StepUpTokenHeader, stepUpToken);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
