using System.Net;
using System.Net.Http.Json;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.MockInternalServices;
using UKPS.Api.WebApi.Controllers;
using UKPS.Api.WebApi.InternalServices.Authentication;
using InitiateUpdateMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.MultiFactorAuthenticationUpdateDto,
    UKPS.Api.Application.Authentication.Errors.InitiateMultiFactorAuthenticationUpdateError
>;
using InitiateUpdateSmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.InitiateSmsMultiFactorAuthenticationUpdateError>;
using RefreshAuthenticationTokenResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;
using VerifyMultiFactorAuthenticationUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationUpdateError>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class MultiFactorAuthenticationControllerTests
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string ControllerPath = "mfa";
    private const string AccessToken = "access-token";
    private const string StepUpToken = "the-token";

    private readonly DateTime _currentDateTime = new(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly IIdentityAdministrationService _mockedAuthorisationService =
        Substitute.For<IIdentityAdministrationService>();
    private readonly ILoginService _mockedLoginService = Substitute.For<ILoginService>();
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    private readonly AuthenticationCredentialsDto _validAuthenticationCredentials = new()
    {
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
    };

    public MultiFactorAuthenticationControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _factory = factory;
        _client = CreateClient(devAuthenticationEnabled: true);

        _mockedLoginService
            .RefreshAuthenticationToken(
                Arg.Any<RefreshAuthenticationTokenCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(RefreshAuthenticationTokenResult.Ok(_validAuthenticationCredentials));
        _mockedLoginService
            .SignOut(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        _mockedLoginService
            .InitiateForgottenPasswordProcedure(
                Arg.Any<InitiateForgottenPasswordProcedureCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<InitiateForgottenPasswordProcedureError>.Ok());
        _mockedLoginService
            .ConfirmNewPassword(Arg.Any<ConfirmNewPasswordCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result<ConfirmNewPasswordError>.Ok());
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_ShouldReturnValuesFromServiceMethod()
    {
        var expectedValues = new MultiFactorAuthenticationUpdateDto()
        {
            OtpAuthUri = new Uri(
                "otpauth://totp/MyApp:test@example.com?secret=JBSWY3DPEHPK3PXP&issuer=MyApp"
            ),
        };
        MockInitiateUpdate(InitiateUpdateMultiFactorAuthenticationResult.Ok(expectedValues));
        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<MultiFactorAuthenticationUpdateDto>(
            TestContext.Current.CancellationToken
        );
        content.ShouldBe(expectedValues);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(StepUpToken)]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenReauthenticationRequired_ShouldPassTheHeaderAndReturn403(
        string? stepUpToken
    )
    {
        MockInitiateUpdate(
            InitiateUpdateMultiFactorAuthenticationResult.Err(
                new InitiateMultiFactorAuthenticationUpdateError.ReauthenticationRequired()
            )
        );

        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest(stepUpToken);

        await ShouldRequireReauthentication(response);
        await _mockedAuthorisationService
            .Received(1)
            .InitiateUpdateMultiFactorAuthentication(
                AccessToken,
                stepUpToken,
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("update")]
    [InlineData("sms/update")]
    public async Task InitiateUpdate_WhenNotAuthenticated_ShouldReturn401AndNotCallService(
        string path
    )
    {
        using HttpClient client = CreateClient(devAuthenticationEnabled: false);

        var response = await client.PostAsJsonAsync(
            new Uri($"/{ControllerPath}/{path}", UriKind.Relative),
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" },
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        _mockedAuthorisationService.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_ShouldPassParametersToServiceMethod()
    {
        MockVerifyMultiFactorAuthenticationUpdate(VerifyMultiFactorAuthenticationUpdateResult.Ok());
        var code = "123456";
        _ = await SendVerifyMultiFactorAuthenticationUpdateRequest(x => x with { Code = code });
        await _mockedAuthorisationService
            .Received(1)
            .VerifyMultiFactorAuthenticationUpdate(
                AccessToken,
                new VerifyMultiFactorAuthenticationUpdateCommand() { Code = code },
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WhenSuccess_ShouldReturn200()
    {
        MockVerifyMultiFactorAuthenticationUpdate(VerifyMultiFactorAuthenticationUpdateResult.Ok());
        var response = await SendVerifyMultiFactorAuthenticationUpdateRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WhenInvalidCode_ShouldReturn400()
    {
        MockVerifyMultiFactorAuthenticationUpdate(
            VerifyMultiFactorAuthenticationUpdateResult.Err(
                new VerifyMultiFactorAuthenticationUpdateError.InvalidCode()
            )
        );
        var response = await SendVerifyMultiFactorAuthenticationUpdateRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenPhoneNumberInvalid_ShouldReturn400AndNotCallService()
    {
        var command = new UpdateSmsMultiFactorAuthenticationCommand
        {
            PhoneNumber = "not-a-phone-number",
        };

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(command);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockedAuthorisationService
            .DidNotReceive()
            .InitiateUpdateSmsMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenPhoneNumberValid_ShouldPassE164NumberToService()
    {
        MockInitiateSmsUpdate(InitiateUpdateSmsMultiFactorAuthenticationResult.Ok());

        var command = new UpdateSmsMultiFactorAuthenticationCommand
        {
            PhoneNumber = "07123 123123",
        };

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(command);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedAuthorisationService
            .Received(1)
            .InitiateUpdateSmsMultiFactorAuthentication(
                AccessToken,
                "+447123123123",
                StepUpToken,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenReauthenticationRequired_ShouldReturn403()
    {
        MockInitiateSmsUpdate(
            InitiateUpdateSmsMultiFactorAuthenticationResult.Err(
                new InitiateSmsMultiFactorAuthenticationUpdateError.ReauthenticationRequired()
            )
        );

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" },
            stepUpToken: null
        );

        await ShouldRequireReauthentication(response);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenSuccess_ShouldReturn200()
    {
        var command = new VerifySmsMultiFactorAuthenticationUpdateCommand { Code = "123456" };

        var response = await SendVerifyUpdateSmsMultiFactorAuthenticationRequest(command);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedAuthorisationService
            .Received(1)
            .VerifyUpdateSmsMultiFactorAuthentication(
                AccessToken,
                command.Code,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenCognitoThrows_ShouldReturn400()
    {
        _mockedAuthorisationService
            .When(x =>
                x.VerifyUpdateSmsMultiFactorAuthentication(
                    Arg.Any<string>(),
                    Arg.Any<string>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Throws(new CodeMismatchException("Invalid code."));

        var response = await SendVerifyUpdateSmsMultiFactorAuthenticationRequest(
            new VerifySmsMultiFactorAuthenticationUpdateCommand { Code = "123456" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        string body = await response.Content.ReadAsStringAsync(
            TestContext.Current.CancellationToken
        );
        body.ShouldContain("Invalid multi-factor authentication code.");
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
                    services.RemoveAll<ILoginService>();
                    services.RemoveAll<IIdentityAdministrationService>();
                    services.AddSingleton(_mockedLoginService);
                    services.AddSingleton(_mockedAuthorisationService);
                    services.AddSingleton<IDateTimeProvider>(
                        new FakeDateTimeProvider(_currentDateTime)
                    );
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

    private void MockInitiateUpdate(InitiateUpdateMultiFactorAuthenticationResult result) =>
        _mockedAuthorisationService
            .InitiateUpdateMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);

    private void MockInitiateSmsUpdate(InitiateUpdateSmsMultiFactorAuthenticationResult result) =>
        _mockedAuthorisationService
            .InitiateUpdateSmsMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);

    private static async Task ShouldRequireReauthentication(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem
            .ShouldNotBeNull()
            .Type.ShouldBe(ReauthenticationController.ReauthenticationRequiredProblemType);
    }

    private void MockVerifyMultiFactorAuthenticationUpdate(
        VerifyMultiFactorAuthenticationUpdateResult expectedValues
    )
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthenticationUpdate(
                AccessToken,
                Arg.Any<VerifyMultiFactorAuthenticationUpdateCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(expectedValues);
    }

    private async Task<HttpResponseMessage> SendInitiateUpdateMultiFactorAuthenticationRequest(
        string? stepUpToken = StepUpToken
    )
    {
        using var content = new StringContent(string.Empty);
        return await SendWithStepUpToken("update", content, stepUpToken);
    }

    private async Task<HttpResponseMessage> SendWithStepUpToken(
        string path,
        HttpContent content,
        string? stepUpToken
    )
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            new Uri($"/{ControllerPath}/{path}", UriKind.Relative)
        )
        {
            Content = content,
        };
        if (stepUpToken is not null)
        {
            request.Headers.Add(ReauthenticationController.StepUpTokenHeader, stepUpToken);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private Task<HttpResponseMessage> SendVerifyMultiFactorAuthenticationUpdateRequest(
        Func<
            VerifyMultiFactorAuthenticationUpdateCommand,
            VerifyMultiFactorAuthenticationUpdateCommand
        >? overrides = null
    )
    {
        var defaultCommand = new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" };
        var command = overrides is null ? defaultCommand : overrides(defaultCommand);
        return _client.PostAsJsonAsync(
            new Uri($"/{ControllerPath}/verify", UriKind.Relative),
            command,
            TestContext.Current.CancellationToken
        );
    }

    private async Task<HttpResponseMessage> SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
        UpdateSmsMultiFactorAuthenticationCommand command,
        string? stepUpToken = StepUpToken
    )
    {
        using var content = JsonContent.Create(command);
        return await SendWithStepUpToken("sms/update", content, stepUpToken);
    }

    private Task<HttpResponseMessage> SendVerifyUpdateSmsMultiFactorAuthenticationRequest(
        VerifySmsMultiFactorAuthenticationUpdateCommand command
    )
    {
        return _client.PostAsJsonAsync(
            new Uri($"/{ControllerPath}/sms/verify", UriKind.Relative),
            command,
            TestContext.Current.CancellationToken
        );
    }
}
