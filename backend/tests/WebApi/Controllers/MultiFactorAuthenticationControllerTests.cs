using System.Net;
using System.Net.Http.Json;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using SendSmsVerificationCodeResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.SendSmsVerificationCodeError>;
using VerifyMultiFactorAuthenticationUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationUpdateError>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class MultiFactorAuthenticationControllerTests
    : IClassFixture<WebApplicationFactory<Program>>
{
    private const string ControllerPath = "mfa";
    private const string AccessToken = "access-token";
    private const string StepUpToken = "step-up-token";

    private readonly DateTime _currentDateTime = new(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private readonly IIdentityAdministrationService _mockedAuthorisationService =
        Substitute.For<IIdentityAdministrationService>();
    private readonly ILoginService _mockedLoginService = Substitute.For<ILoginService>();
    private readonly IReauthenticationService _mockedReauthenticationService =
        Substitute.For<IReauthenticationService>();
    private readonly ConsumedStepUpToken _consumedStepUpToken = new(
        userId: 1,
        tokenHash: "token-hash",
        expiresAt: new DateTime(2024, 6, 1, 12, 5, 0, DateTimeKind.Utc),
        tokensValidAfter: null
    );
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

        _mockedReauthenticationService
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>())
            .Returns(_consumedStepUpToken);

        _mockedLoginService
            .RefreshAuthenticationToken(
                Arg.Any<RefreshAuthenticationTokenCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InitiatedAuthenticationResult.Ok(_validAuthenticationCredentials));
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
        _mockedAuthorisationService
            .InitiateUpdateMultiFactorAuthentication(AccessToken, Arg.Any<CancellationToken>())
            .Returns(expectedValues);
        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var content = await response.Content.ReadFromJsonAsync<MultiFactorAuthenticationUpdateDto>(
            TestContext.Current.CancellationToken
        );
        content.ShouldBe(expectedValues);
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenStepUpTokenValid_ShouldConsumeTokenFromHeader()
    {
        _mockedAuthorisationService
            .InitiateUpdateMultiFactorAuthentication(AccessToken, Arg.Any<CancellationToken>())
            .Returns(
                new MultiFactorAuthenticationUpdateDto { OtpAuthUri = new Uri("otpauth://x") }
            );

        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedReauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenStepUpTokenMissingOrInvalid_ShouldReturn403AndNotCallService(
        string? stepUpToken
    )
    {
        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest(stepUpToken);

        await ShouldBeReauthenticationRequired(response);
        await _mockedAuthorisationService
            .DidNotReceive()
            .InitiateUpdateMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenSuccess_ShouldNotRestoreStepUpToken()
    {
        _mockedAuthorisationService
            .InitiateUpdateMultiFactorAuthentication(AccessToken, Arg.Any<CancellationToken>())
            .Returns(
                new MultiFactorAuthenticationUpdateDto { OtpAuthUri = new Uri("otpauth://x") }
            );

        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedReauthenticationService
            .DidNotReceive()
            .RestoreStepUpToken(Arg.Any<ConsumedStepUpToken>());
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenCognitoFails_ShouldRestoreStepUpToken()
    {
        _mockedAuthorisationService
            .InitiateUpdateMultiFactorAuthentication(AccessToken, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InternalErrorException("Cognito failed."));

        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        await _mockedReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenUnauthenticated_ShouldReturn401AndNotConsumeToken()
    {
        HttpClient client = CreateClient(devAuthenticationEnabled: false);

        var response = await SendInitiateUpdateMultiFactorAuthenticationRequest(
            StepUpToken,
            client
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockedReauthenticationService
            .DidNotReceive()
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>());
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
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenPhoneNumberValid_ShouldPassE164NumberToService()
    {
        _mockedAuthorisationService
            .InitiateUpdateSmsMultiFactorAuthentication(
                AccessToken,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(SendSmsVerificationCodeResult.Ok());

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
                Arg.Any<CancellationToken>()
            );
        await _mockedReauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenSuccess_ShouldRestoreStepUpTokenUntilVerified()
    {
        MockInitiateUpdateSms(SendSmsVerificationCodeResult.Ok());

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
        await _mockedReauthenticationService.DidNotReceive().ClearStepUpToken();
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenCognitoThrows_ShouldRestoreStepUpToken()
    {
        _mockedAuthorisationService
            .InitiateUpdateSmsMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InternalErrorException("Cognito failed."));

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        await _mockedReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenCodeDeliveryFails_ShouldReturn400AndRestoreStepUpToken()
    {
        MockInitiateUpdateSms(
            SendSmsVerificationCodeResult.Err(new SendSmsVerificationCodeError.CodeDeliveryFailed())
        );

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockedReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenTooManyRequests_ShouldReturn429AndRestoreStepUpToken()
    {
        MockInitiateUpdateSms(
            SendSmsVerificationCodeResult.Err(new SendSmsVerificationCodeError.TooManyRequests())
        );

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            new UpdateSmsMultiFactorAuthenticationCommand { PhoneNumber = "07123 123123" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        await _mockedReauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenPhoneNumberInvalid_ShouldNotConsumeStepUpToken()
    {
        var command = new UpdateSmsMultiFactorAuthenticationCommand
        {
            PhoneNumber = "not-a-phone-number",
        };

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(command);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await _mockedReauthenticationService
            .DidNotReceive()
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong-token")]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenStepUpTokenMissingOrInvalid_ShouldReturn403AndNotCallService(
        string? stepUpToken
    )
    {
        var command = new UpdateSmsMultiFactorAuthenticationCommand
        {
            PhoneNumber = "07123 123123",
        };

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            command,
            stepUpToken
        );

        await ShouldBeReauthenticationRequired(response);
        await _mockedAuthorisationService
            .DidNotReceive()
            .InitiateUpdateSmsMultiFactorAuthentication(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenUnauthenticated_ShouldReturn401AndNotConsumeToken()
    {
        HttpClient client = CreateClient(devAuthenticationEnabled: false);
        var command = new UpdateSmsMultiFactorAuthenticationCommand
        {
            PhoneNumber = "07123 123123",
        };

        var response = await SendInitiateUpdateSmsMultiFactorAuthenticationRequest(
            command,
            StepUpToken,
            client
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await _mockedReauthenticationService
            .DidNotReceive()
            .TryConsumeStepUpToken(Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenSuccess_ShouldUseUpStepUpToken()
    {
        var response = await SendVerifyUpdateSmsMultiFactorAuthenticationRequest(
            new VerifySmsMultiFactorAuthenticationUpdateCommand { Code = "123456" }
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await _mockedReauthenticationService.Received(1).ClearStepUpToken();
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
        await _mockedReauthenticationService.DidNotReceive().ClearStepUpToken();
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
                    services.RemoveAll<IReauthenticationService>();
                    services.AddSingleton(_mockedLoginService);
                    services.AddSingleton(_mockedAuthorisationService);
                    services.AddSingleton(_mockedReauthenticationService);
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

    private static async Task ShouldBeReauthenticationRequired(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(
            TestContext.Current.CancellationToken
        );
        problem.ShouldNotBeNull();
        problem.Type.ShouldBe(ReauthenticationController.ReauthenticationRequiredProblemType);
        problem.Title.ShouldBe("Re-authentication required.");
    }

    private static HttpRequestMessage CreateStepUpRequest(
        string path,
        string? stepUpToken,
        HttpContent content
    )
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative))
        {
            Content = content,
        };
        if (stepUpToken is not null)
        {
            request.Headers.Add(ReauthenticationController.StepUpTokenHeader, stepUpToken);
        }

        return request;
    }

    private async Task<HttpResponseMessage> SendInitiateUpdateMultiFactorAuthenticationRequest(
        string? stepUpToken = StepUpToken,
        HttpClient? client = null
    )
    {
        using var request = CreateStepUpRequest(
            $"/{ControllerPath}/update",
            stepUpToken,
            new StringContent(string.Empty)
        );
        return await (client ?? _client).SendAsync(request, TestContext.Current.CancellationToken);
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
        string? stepUpToken = StepUpToken,
        HttpClient? client = null
    )
    {
        using var request = CreateStepUpRequest(
            $"/{ControllerPath}/sms/update",
            stepUpToken,
            JsonContent.Create(command)
        );
        return await (client ?? _client).SendAsync(request, TestContext.Current.CancellationToken);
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

    private void MockInitiateUpdateSms(SendSmsVerificationCodeResult result) =>
        _mockedAuthorisationService
            .InitiateUpdateSmsMultiFactorAuthentication(
                AccessToken,
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(result);
}
