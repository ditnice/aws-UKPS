using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Bogus;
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
using UKPS.Api.WebApi;
using UKPS.Api.WebApi.CustomResponses;
using UKPS.Api.WebApi.InternalServices.Authentication;
using InitiatedAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using RefreshAuthenticationTokenResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;
using ResendSetupTokenResult = UKPS.Api.Application.Common.Result<
    System.Guid,
    UKPS.Api.Application.Authentication.Errors.ResendSetupTokenError
>;
using SetupUserResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.MultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifyMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.Tests.WebApi.Controllers;

public class AuthenticationControllerTests : IClassFixture<WebApplicationFactory<Program>>
{
    private const string AccessTokenCookieName = "access_token";
    private const string RefreshTokenCookieName = "refresh_token";
    private const string CsrfCookieName = "csrf_token";

    private const string LoginUrl = "/auth/login";
    private const string RespondToMultiFactorAuthenticationChallengeUrl = "/auth/mfa";
    private const string RespondToMultiFactorAuthenticationSetupChallengeUrl = "/auth/mfa-setup";
    private const string RefreshUrl = "/auth/refresh";
    private const string SignOutUrl = "/auth/sign-out";
    private const string ValidateSetupTokenUrl = "/auth/validate-setup-token";
    private const string ResendSetupTokenUrl = "/auth/resend-setup-token";
    private const string SetupUserUrl = "/auth/setup-user";
    private const string VerifyMultiFactorAuthenticationUrl = "/auth/verify-mfa";

    private readonly DateTime _currentDateTime = new(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private DateTimeOffset CurrentDateTimOffset => new(_currentDateTime, TimeSpan.Zero);
    private readonly IIdentityAdministrationService _mockedAuthorisationService =
        Substitute.For<IIdentityAdministrationService>();
    private readonly ILoginService _mockedLoginService = Substitute.For<ILoginService>();
    private readonly Guid _defaultSetupToken = Guid.Parse("48b5becd-f98c-4897-98aa-be37eecb6a68");
    private readonly HttpClient _client;
    private readonly LoginRequest _defaultLoginRequest = new()
    {
        Username = "username",
        Password = "password",
    };
    private readonly RespondToMultiFactorAuthenticationChallengeCommand _respondToMultiFactorAuthenticationChallengeCommand =
        new()
        {
            Username = "username",
            Code = "code",
            AuthenticationSession = "authentication-session",
        };
    private readonly SetupUserCommand _defaultSetupUserCommand = new()
    {
        NewPassword = "password",
        SetupToken = Guid.Parse("48b5becd-f98c-4897-98aa-be37eecb6a68"),
    };
    private readonly ResendSetupTokenCommand _defaultResendSetupTokenCommand = new()
    {
        SetupToken = Guid.Parse("48b5becd-f98c-4897-98aa-be37eecb6a68"),
    };
    private readonly VerifyMultiFactorAuthenticationCommand _defaultVerifyMultiFactorAuthenticationCommand =
        new()
        {
            SetupToken = Guid.Parse("48b5becd-f98c-4897-98aa-be37eecb6a68"),
            Code = "234523",
            AuthenticationSession = "8743qfu34_gcfp3984fcn)3o4h34c98f349c_8h34",
        };
    private readonly AuthenticationCredentialsDto _validAuthenticationCredentials = new()
    {
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
    };

    public AuthenticationControllerTests(WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);

        _client = factory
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
                });
                builder.ConfigureNoDatabase();
                builder.UseSetting("AWS:LoadSecrets", $"{false}");
                builder.UseSetting(
                    $"{DevAuthenticationOptions.SectionName}:{nameof(DevAuthenticationOptions.IsEnabled)}",
                    $"{true}"
                );
            })
            .CreateClient();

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
    public async Task Login_ShouldSetAccessTokenCookieOnSuccess()
    {
        _mockedLoginService
            .Login(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .Returns(InitiatedAuthenticationResult.Ok(_validAuthenticationCredentials));

        var response = await _client.PostAsJsonAsync(
            new Uri(LoginUrl, UriKind.Relative),
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssertCookiesAreSetCorrectly(response.Headers, _validAuthenticationCredentials);
    }

    [Fact]
    public async Task Login_ShouldReturnUnauthorisedOnUnauthorised()
    {
        _mockedLoginService
            .Login(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                InitiatedAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised())
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(LoginUrl, UriKind.Relative),
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task Login_WhenPendingEmailHasExpired_ShouldReturnBadRequestWithPendingEmailExpiredCode()
    {
        _mockedLoginService
            .Login(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                InitiatedAuthenticationResult.Err(
                    new InitiateAuthenticationError.PendingEmailExpired()
                )
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(LoginUrl, UriKind.Relative),
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var body = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken),
            cancellationToken: TestContext.Current.CancellationToken
        );
        body.RootElement.GetProperty("code")
            .GetString()
            .ShouldBe(nameof(AuthenticationFailCode.PendingEmailExpired));

        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task Login_ShouldReturnUnauthorisedAndChallengeDetailsOnChallenge()
    {
        var challengeError = new InitiateAuthenticationError.Challenge(
            UkpsChallengeType.MultiFactorAuthenticationRequired,
            "session-id"
        );
        _mockedLoginService
            .Login(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .Returns(InitiatedAuthenticationResult.Err(challengeError));

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(LoginUrl, UriKind.Relative),
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        InitiateAuthenticationError.Challenge? data =
            await response.Content.ReadFromJsonAsync<InitiateAuthenticationError.Challenge>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        data.ShouldBe(challengeError);
    }

    [Fact]
    public async Task Login_WhenMfaMustBeSetUp_ShouldReturnUnauthorisedWithTheOtpAuthUri()
    {
        var otpAuthUri = new Uri(
            "otpauth://totp/UK%20PharmaScan%3Auser%40example.com?secret=JBSWY3DPEHPK3PXP"
        );
        _mockedLoginService
            .Login(Arg.Any<LoginRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                InitiatedAuthenticationResult.Err(
                    new InitiateAuthenticationError.Challenge(
                        UkpsChallengeType.MultiFactorAuthenticationSetupRequired,
                        "session-id"
                    )
                    {
                        OtpAuthUri = otpAuthUri,
                    }
                )
            );

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(LoginUrl, UriKind.Relative),
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using JsonDocument body = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken),
            cancellationToken: TestContext.Current.CancellationToken
        );
        body.RootElement.GetProperty("challengeType")
            .GetString()
            .ShouldBe(nameof(UkpsChallengeType.MultiFactorAuthenticationSetupRequired));
        body.RootElement.GetProperty("authenticationSession").GetString().ShouldBe("session-id");
        new Uri(body.RootElement.GetProperty("otpAuthUri").GetString()!).ShouldBe(otpAuthUri);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_ShouldSetAccessTokenCookieOnSuccess()
    {
        _mockedLoginService
            .RespondToMultiFactorAuthenticationSetupChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationSetupChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InitiatedAuthenticationResult.Ok(_validAuthenticationCredentials));

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationSetupChallengeUrl, UriKind.Relative),
            CreateSetupChallengeCommand(),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertCookiesAreSetCorrectly(response.Headers, _validAuthenticationCredentials);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_ShouldReturnUnauthorisedOnUnauthorised()
    {
        _mockedLoginService
            .RespondToMultiFactorAuthenticationSetupChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationSetupChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                InitiatedAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised())
            );

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationSetupChallengeUrl, UriKind.Relative),
            CreateSetupChallengeCommand(),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSessionHasExpired_ShouldReturnUnauthorisedWithSessionExpiredCode()
    {
        _mockedLoginService
            .RespondToMultiFactorAuthenticationSetupChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationSetupChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                InitiatedAuthenticationResult.Err(new InitiateAuthenticationError.SessionExpired())
            );

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationSetupChallengeUrl, UriKind.Relative),
            CreateSetupChallengeCommand(),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using JsonDocument body = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken),
            cancellationToken: TestContext.Current.CancellationToken
        );
        body.RootElement.GetProperty("code")
            .GetString()
            .ShouldBe(nameof(AuthenticationFailCode.AuthenticationSessionExpired));
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenAFieldIsInvalid_ShouldReturnABadRequest()
    {
        Func<
            RespondToMultiFactorAuthenticationSetupChallengeCommand,
            RespondToMultiFactorAuthenticationSetupChallengeCommand
        >[] modifiers =
        [
            x => x with { Username = string.Empty },
            x => x with { Code = string.Empty },
            x => x with { AuthenticationSession = string.Empty },
            x => x with { Code = "12345" },
            x => x with { Code = "abcdef" },
            x => x with { AuthenticationSession = new string('a', 19) },
            x => x with { AuthenticationSession = new string('a', 4097) },
        ];

        foreach (var modifier in modifiers)
        {
            HttpResponseMessage response = await _client.PostAsJsonAsync(
                new Uri(RespondToMultiFactorAuthenticationSetupChallengeUrl, UriKind.Relative),
                modifier(CreateSetupChallengeCommand()),
                TestContext.Current.CancellationToken
            );

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    private static RespondToMultiFactorAuthenticationSetupChallengeCommand CreateSetupChallengeCommand() =>
        new()
        {
            Username = "user@example.com",
            Code = "123456",
            AuthenticationSession = new string('a', 20),
        };

    [Fact]
    public async Task Login_WhenEitherUsernameOrPasswordAreNotSet_ShouldReturnABadRequest()
    {
        Func<LoginRequest, LoginRequest>[] modifiers =
        [
            (x) => x with { Username = null! },
            (x) => x with { Username = string.Empty },
            (x) => x with { Password = null! },
            (x) => x with { Password = string.Empty },
        ];

        foreach (var modifier in modifiers)
        {
            var response = await _client.PostAsJsonAsync(
                new Uri(LoginUrl, UriKind.Relative),
                modifier(_defaultLoginRequest),
                TestContext.Current.CancellationToken
            );

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            AssertCookiesDoNotExist(response.Headers);
        }
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_ShouldSetAccessTokenCookieOnSuccess()
    {
        _mockedLoginService
            .RespondToMultiFactorAuthenticationChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InitiatedAuthenticationResult.Ok(_validAuthenticationCredentials));

        var response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationChallengeUrl, UriKind.Relative),
            _respondToMultiFactorAuthenticationChallengeCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssertCookiesAreSetCorrectly(response.Headers, _validAuthenticationCredentials);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_ShouldReturnUnauthorisedOnUnauthorised()
    {
        _mockedLoginService
            .RespondToMultiFactorAuthenticationChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                InitiatedAuthenticationResult.Err(new InitiateAuthenticationError.Unauthorised())
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationChallengeUrl, UriKind.Relative),
            _respondToMultiFactorAuthenticationChallengeCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_ShouldReturnUnauthorisedAndChallengeDetailsOnChallenge()
    {
        var challengeError = new InitiateAuthenticationError.Challenge(
            UkpsChallengeType.MultiFactorAuthenticationRequired,
            "session-id"
        );
        _mockedLoginService
            .RespondToMultiFactorAuthenticationChallenge(
                Arg.Any<RespondToMultiFactorAuthenticationChallengeCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(InitiatedAuthenticationResult.Err(challengeError));

        HttpResponseMessage response = await _client.PostAsJsonAsync(
            new Uri(RespondToMultiFactorAuthenticationChallengeUrl, UriKind.Relative),
            _respondToMultiFactorAuthenticationChallengeCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        InitiateAuthenticationError.Challenge? data =
            await response.Content.ReadFromJsonAsync<InitiateAuthenticationError.Challenge>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );
        data.ShouldBe(challengeError);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenInvalidParametersProvided_ShouldReturnABadRequest()
    {
        Func<
            RespondToMultiFactorAuthenticationChallengeCommand,
            RespondToMultiFactorAuthenticationChallengeCommand
        >[] modifiers =
        [
            (x) => x with { Username = null! },
            (x) => x with { Username = string.Empty },
            (x) => x with { Code = null! },
            (x) => x with { Code = string.Empty },
            (x) => x with { AuthenticationSession = null! },
            (x) => x with { AuthenticationSession = string.Empty },
        ];

        foreach (var modifier in modifiers)
        {
            var response = await _client.PostAsJsonAsync(
                new Uri(RespondToMultiFactorAuthenticationChallengeUrl, UriKind.Relative),
                modifier(_respondToMultiFactorAuthenticationChallengeCommand),
                TestContext.Current.CancellationToken
            );

            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            AssertCookiesDoNotExist(response.Headers);
        }
    }

    [Fact]
    public async Task ValidateSetupToken_ShouldReturnOkOnValidToken()
    {
        _mockedAuthorisationService
            .Validate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result<SetupTokenValidationError>.Ok());

        var response = await _client.GetAsync(
            new Uri($"{ValidateSetupTokenUrl}?setupToken={_defaultSetupToken}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ValidateSetupToken_ShouldReturnGoneWhenTokenHasExpired()
    {
        _mockedAuthorisationService
            .Validate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<SetupTokenValidationError>.Err(new SetupTokenValidationError.Expired())
            );

        var response = await _client.GetAsync(
            new Uri($"{ValidateSetupTokenUrl}?setupToken={_defaultSetupToken}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task ValidateSetupToken_ShouldReturnNotFoundWhenTokenDoesNotExist()
    {
        _mockedAuthorisationService
            .Validate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<SetupTokenValidationError>.Err(new SetupTokenValidationError.DoesNotExist())
            );

        var response = await _client.GetAsync(
            new Uri($"{ValidateSetupTokenUrl}?setupToken={_defaultSetupToken}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ValidateSetupToken_ShouldReturnConflictWhenTokenHasBeenConsumed()
    {
        _mockedAuthorisationService
            .Validate(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<SetupTokenValidationError>.Err(new SetupTokenValidationError.Consumed())
            );

        var response = await _client.GetAsync(
            new Uri($"{ValidateSetupTokenUrl}?setupToken={_defaultSetupToken}", UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ValidateSetupToken_WhenTokenIsMissing_ShouldReturnBadRequest()
    {
        var response = await _client.GetAsync(
            new Uri(ValidateSetupTokenUrl, UriKind.Relative),
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldReturnOkOnSuccess()
    {
        var expectedCorrelationId = Guid.CreateVersion7();
        _mockedAuthorisationService
            .ResendSetupToken(Arg.Any<ResendSetupTokenCommand>(), Arg.Any<CancellationToken>())
            .Returns(ResendSetupTokenResult.Ok(expectedCorrelationId));

        var response = await _client.PostAsJsonAsync(
            new Uri(ResendSetupTokenUrl, UriKind.Relative),
            _defaultResendSetupTokenCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        ResendSetupTokenResponse? body =
            await response.Content.ReadFromJsonAsync<ResendSetupTokenResponse>(
                TestContext.Current.CancellationToken
            );
        body.ShouldNotBeNull().CorrelationId.ShouldBe(expectedCorrelationId);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldReturnBadRequestWhenRequestIsInvalid()
    {
        _mockedAuthorisationService
            .ResendSetupToken(Arg.Any<ResendSetupTokenCommand>(), Arg.Any<CancellationToken>())
            .Returns(
                ResendSetupTokenResult.Err(new ResendSetupTokenError.InvalidTokenCombination())
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(ResendSetupTokenUrl, UriKind.Relative),
            _defaultResendSetupTokenCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldReturnNotFoundWhenTokenDoesNotExist()
    {
        _mockedAuthorisationService
            .ResendSetupToken(Arg.Any<ResendSetupTokenCommand>(), Arg.Any<CancellationToken>())
            .Returns(ResendSetupTokenResult.Err(new ResendSetupTokenError.DoesNotExist()));

        var response = await _client.PostAsJsonAsync(
            new Uri(ResendSetupTokenUrl, UriKind.Relative),
            _defaultResendSetupTokenCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldReturnConflictWhenTokenHasBeenConsumed()
    {
        _mockedAuthorisationService
            .ResendSetupToken(Arg.Any<ResendSetupTokenCommand>(), Arg.Any<CancellationToken>())
            .Returns(ResendSetupTokenResult.Err(new ResendSetupTokenError.Consumed()));

        var response = await _client.PostAsJsonAsync(
            new Uri(ResendSetupTokenUrl, UriKind.Relative),
            _defaultResendSetupTokenCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldReturnForbiddenWhenTooManyAttemptsHaveBeenMade()
    {
        _mockedAuthorisationService
            .ResendSetupToken(Arg.Any<ResendSetupTokenCommand>(), Arg.Any<CancellationToken>())
            .Returns(ResendSetupTokenResult.Err(new ResendSetupTokenError.TooManyAttempts()));

        var response = await _client.PostAsJsonAsync(
            new Uri(ResendSetupTokenUrl, UriKind.Relative),
            _defaultResendSetupTokenCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnOkOnSuccess()
    {
        var exampleResponse = new MultiFactorAuthenticationSetupDtoFaker().Generate();
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Ok(exampleResponse));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var responseBody =
            await response.Content.ReadFromJsonAsync<MultiFactorAuthenticationSetupDto>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );

        responseBody.ShouldNotBeNull();
        responseBody.ShouldBeEquivalentTo(exampleResponse);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnConflictWhenTokenHasBeenConsumed()
    {
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Err(new UserSetupError.Consumed()));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnBadRequestWhenPasswordIsInvalid()
    {
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Err(new UserSetupError.InvalidPassword()));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnGoneWhenTokenHasExpired()
    {
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Err(new UserSetupError.Expired()));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Gone);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnNotFoundWhenTokenDoesNotExist()
    {
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Err(new UserSetupError.DoesNotExist()));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SetupUser_ShouldReturnUnauthorisedResultWhenNotAuthorised()
    {
        _mockedAuthorisationService
            .SetupUser(Arg.Any<SetupUserCommand>(), Arg.Any<CancellationToken>())
            .Returns(SetupUserResult.Err(new UserSetupError.Unauthorised()));

        var response = await _client.PostAsJsonAsync(
            new Uri(SetupUserUrl, UriKind.Relative),
            _defaultSetupUserCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthentication_ShouldReturnOkOnValidRequest()
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthentication(
                _defaultVerifyMultiFactorAuthenticationCommand,
                Arg.Any<CancellationToken>()
            )
            .Returns(VerifyMultiFactorAuthenticationResult.Ok(_validAuthenticationCredentials));

        var response = await _client.PostAsJsonAsync(
            new Uri(VerifyMultiFactorAuthenticationUrl, UriKind.Relative),
            _defaultVerifyMultiFactorAuthenticationCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertCookiesAreSetCorrectly(response.Headers, _validAuthenticationCredentials);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthentication_ShouldReturnBadRequestOnInvalidCode()
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthentication(
                _defaultVerifyMultiFactorAuthenticationCommand,
                Arg.Any<CancellationToken>()
            )
            .Returns(
                VerifyMultiFactorAuthenticationResult.Err(
                    new VerifyMultiFactorAuthenticationError.InvalidCode()
                )
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(VerifyMultiFactorAuthenticationUrl, UriKind.Relative),
            _defaultVerifyMultiFactorAuthenticationCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthentication_ShouldReturnNotFoundWhenTokenDoesNotExist()
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthentication(
                Arg.Any<VerifyMultiFactorAuthenticationCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                VerifyMultiFactorAuthenticationResult.Err(
                    new VerifyMultiFactorAuthenticationError.DoesNotExist()
                )
            );

        var response = await _client.PostAsJsonAsync(
            new Uri(VerifyMultiFactorAuthenticationUrl, UriKind.Relative),
            _defaultVerifyMultiFactorAuthenticationCommand,
            TestContext.Current.CancellationToken
        );

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthentication_ShouldReturnPassDataToTheService()
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthentication(
                _defaultVerifyMultiFactorAuthenticationCommand,
                Arg.Any<CancellationToken>()
            )
            .Returns(VerifyMultiFactorAuthenticationResult.Ok(_validAuthenticationCredentials));

        var _ = await _client.PostAsJsonAsync(
            new Uri(VerifyMultiFactorAuthenticationUrl, UriKind.Relative),
            _defaultVerifyMultiFactorAuthenticationCommand,
            TestContext.Current.CancellationToken
        );

        await _mockedAuthorisationService
            .Received(1)
            .VerifyMultiFactorAuthentication(
                _defaultVerifyMultiFactorAuthenticationCommand,
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task VerifyMultiFactorAuthentication_WhenParametersAreMissing_ShouldReturnBadRequest()
    {
        _mockedAuthorisationService
            .VerifyMultiFactorAuthentication(
                _defaultVerifyMultiFactorAuthenticationCommand,
                Arg.Any<CancellationToken>()
            )
            .Returns(VerifyMultiFactorAuthenticationResult.Ok(_validAuthenticationCredentials));

        Func<
            VerifyMultiFactorAuthenticationCommand,
            VerifyMultiFactorAuthenticationCommand
        >[] modifiers =
        [
            x => x with { Code = string.Empty },
            x => x with { AuthenticationSession = string.Empty },
        ];

        foreach (var modifier in modifiers)
        {
            var response = await _client.PostAsJsonAsync(
                new Uri(VerifyMultiFactorAuthenticationUrl, UriKind.Relative),
                modifier(_defaultVerifyMultiFactorAuthenticationCommand),
                TestContext.Current.CancellationToken
            );
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Refresh_ShouldUpdateCookiesAndReturnOkResponse()
    {
        var response = await SendRefreshRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        AssertCookiesAreSetCorrectly(response.Headers, _validAuthenticationCredentials);
    }

    [Fact]
    public async Task Refresh_ShouldPassTheRefreshCookieToTheLoginService()
    {
        await SendRefreshRequest(refreshCookie: "test-refresh-token");

        await _mockedLoginService
            .Received(1)
            .RefreshAuthenticationToken(
                Arg.Is<RefreshAuthenticationTokenCommand>(x =>
                    x.RefreshToken == "test-refresh-token"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Refresh_WhenTheCredentialsAreRejected_ShouldReturnUnauthorisedWithRejectedCode()
    {
        _mockedLoginService
            .RefreshAuthenticationToken(
                Arg.Any<RefreshAuthenticationTokenCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                RefreshAuthenticationTokenResult.Err(
                    new RefreshAuthenticationTokenError.CredentialsRejected()
                )
            );
        var response = await SendRefreshRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetProblemCode(response)).ShouldBe(RefreshFailCode.RefreshCredentialsRejected);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task Refresh_WhenTheRefreshIsUnavailable_ShouldReturnServiceUnavailableWithoutCode()
    {
        _mockedLoginService
            .RefreshAuthenticationToken(
                Arg.Any<RefreshAuthenticationTokenCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                RefreshAuthenticationTokenResult.Err(
                    new RefreshAuthenticationTokenError.Unavailable()
                )
            );
        var response = await SendRefreshRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await GetProblemCode(response)).ShouldBeNull();
        AssertCookiesDoNotExist(response.Headers);
    }

    [Theory]
    [InlineData(null, "test-csrf-token")]
    [InlineData("test-csrf-token", null)]
    [InlineData("versionB", "versionA")]
    public async Task Refresh_WhenCsrfValidationFails_ShouldReturnUnauthorisedWithCsrfCode(
        string? csrfCookie,
        string? csrfHeader
    )
    {
        var response = await SendRefreshRequest(csrfCookie: csrfCookie, csrfHeader: csrfHeader);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await GetProblemCode(response)).ShouldBe(RefreshFailCode.CsrfValidationFailed);
        AssertCookiesDoNotExist(response.Headers);
        await _mockedLoginService
            .DidNotReceive()
            .RefreshAuthenticationToken(
                Arg.Any<RefreshAuthenticationTokenCommand>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SignOut_ShouldRevokeRefreshTokenAndClearCookies()
    {
        var response = await SendSignOutRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertCookiesAreCleared(response.Headers);

        await _mockedLoginService
            .Received(1)
            .SignOut("test-refresh-token", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignOut_WhenRefreshCookieIsMissing_ShouldClearCookies()
    {
        var response = await SendSignOutRequest(refreshCookie: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        AssertCookiesAreCleared(response.Headers);

        await _mockedLoginService.Received(1).SignOut(string.Empty, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignOut_WhenCsrfCookieNotSet_ShouldReturnUnauthorised()
    {
        var response = await SendSignOutRequest(csrfCookie: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task SignOut_WhenCsrfHeaderNotSet_ShouldReturnUnauthorised()
    {
        var response = await SendSignOutRequest(csrfHeader: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        AssertCookiesDoNotExist(response.Headers);
    }

    [Fact]
    public async Task InitiateForgottenPasswordProcedure_WhenSuccess_ReturnsOk()
    {
        _mockedLoginService
            .InitiateForgottenPasswordProcedure(
                Arg.Any<InitiateForgottenPasswordProcedureCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<InitiateForgottenPasswordProcedureError>.Ok());

        var response = await SendInitiateForgottenPasswordProcedureRequest();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task InitiateForgottenPasswordProcedure_ShouldPassCommandToService()
    {
        const string email = "someone@email.com";

        _mockedLoginService
            .InitiateForgottenPasswordProcedure(
                Arg.Any<InitiateForgottenPasswordProcedureCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result<InitiateForgottenPasswordProcedureError>.Ok());

        await SendInitiateForgottenPasswordProcedureRequest(command =>
            command with
            {
                Email = email,
            }
        );

        await _mockedLoginService
            .Received(1)
            .InitiateForgottenPasswordProcedure(
                Arg.Is<InitiateForgottenPasswordProcedureCommand>(c => c.Email == email),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task InitiateForgottenPasswordProcedure_NumberOfAttemptExceeded_Returns429()
    {
        _mockedLoginService
            .InitiateForgottenPasswordProcedure(
                Arg.Any<InitiateForgottenPasswordProcedureCommand>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result<InitiateForgottenPasswordProcedureError>.Err(
                    new InitiateForgottenPasswordProcedureError.NumberOfAttemptsExceeded()
                )
            );

        var response = await SendInitiateForgottenPasswordProcedureRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnSuccess_ShouldReturn200Ok()
    {
        var response = await SendConfirmPasswordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ConfirmNewPassword_ShouldPassCommandToService()
    {
        await SendConfirmPasswordRequest(c =>
            c with
            {
                Email = "someone@email.com",
                ConfirmationCode = "654321",
                NewPassword = "NewPassw0rd!",
            }
        );

        await _mockedLoginService
            .Received(1)
            .ConfirmNewPassword(
                Arg.Is<ConfirmNewPasswordCommand>(c =>
                    c.Email == "someone@email.com"
                    && c.ConfirmationCode == "654321"
                    && c.NewPassword == "NewPassw0rd!"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnCodeMismatch_ShouldReturn400BadRequestAndAValidationProblemDetailsWithConfirmationCodeMarkedWithValidationError()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.CodeMismatch());

        var response = await SendConfirmPasswordRequest();

        await AssertValidationProblem(response, nameof(ConfirmNewPasswordCommand.ConfirmationCode));
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnCodeExpired_ShouldReturn400BadRequestAndAValidationProblemDetailsWithConfirmationCodeMarkedWithValidationError()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.CodeExpired());

        var response = await SendConfirmPasswordRequest();

        await AssertValidationProblem(response, nameof(ConfirmNewPasswordCommand.ConfirmationCode));
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnInvalidPassword_ShouldReturn400BadRequestAndAValidationProblemDetailsWithNewPasswordMarkedWithValidationError()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.InvalidPassword());

        var response = await SendConfirmPasswordRequest();

        await AssertValidationProblem(response, nameof(ConfirmNewPasswordCommand.NewPassword));
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnHistoryPolicyViolation_ShouldReturn400BadRequestAndAValidationProblemDetailsWithNewPasswordMarkedWithValidationError()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.HistoryPolicyViolation());

        var response = await SendConfirmPasswordRequest();

        await AssertValidationProblem(response, nameof(ConfirmNewPasswordCommand.NewPassword));
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnTooManyRequests_ShouldReturn429()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.TooManyRequests());

        var response = await SendConfirmPasswordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenServiceReturnTooManyFailedAttempts_ShouldReturn429()
    {
        MockConfirmNewPasswordResponse(new ConfirmNewPasswordError.TooManyFailedAttempts());

        var response = await SendConfirmPasswordRequest();

        response.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static async Task AssertValidationProblem(
        HttpResponseMessage response,
        string expectedField
    )
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>(
            TestContext.Current.CancellationToken
        );

        problem.ShouldNotBeNull();
        // Case-insensitive: the serializer may camelCase the keys
        problem.Errors.Keys.ShouldContain(key =>
            string.Equals(key, expectedField, StringComparison.OrdinalIgnoreCase)
        );
    }

    private void MockConfirmNewPasswordResponse(ConfirmNewPasswordError error)
    {
        _mockedLoginService
            .ConfirmNewPassword(Arg.Any<ConfirmNewPasswordCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result<ConfirmNewPasswordError>.Err(error));
    }

    private Task<HttpResponseMessage> SendConfirmPasswordRequest(
        Func<ConfirmNewPasswordCommand, ConfirmNewPasswordCommand>? overrides = null
    )
    {
        var defaultCommand = new ConfirmNewPasswordCommand()
        {
            Email = "example@email.com",
            ConfirmationCode = "123456",
            NewPassword = "12345678",
        };
        var command = overrides is null ? defaultCommand : overrides(defaultCommand);
        return _client.PostAsJsonAsync(
            new Uri("/auth/confirm-new-password", UriKind.Relative),
            command,
            TestContext.Current.CancellationToken
        );
    }

    private Task<HttpResponseMessage> SendInitiateForgottenPasswordProcedureRequest(
        Func<
            InitiateForgottenPasswordProcedureCommand,
            InitiateForgottenPasswordProcedureCommand
        >? overrides = null
    )
    {
        var defaultCommand = new InitiateForgottenPasswordProcedureCommand()
        {
            Email = "example@email.com",
        };
        var command = overrides is null ? defaultCommand : overrides(defaultCommand);
        return _client.PostAsJsonAsync(
            new Uri("/auth/initiate-forgotten-password", UriKind.Relative),
            command,
            TestContext.Current.CancellationToken
        );
    }

    private Task<HttpResponseMessage> SendRefreshRequest(
        string? csrfCookie = "test-csrf-token",
        string? csrfHeader = "test-csrf-token",
        string? refreshCookie = null
    )
    {
        return SendCsrfProtectedRequest(RefreshUrl, csrfCookie, csrfHeader, refreshCookie);
    }

    private static async Task<RefreshFailCode?> GetProblemCode(HttpResponseMessage response)
    {
        RefreshProblemDetails? problem =
            await response.Content.ReadFromJsonAsync<RefreshProblemDetails>(
                TestJsonOptions.Default,
                TestContext.Current.CancellationToken
            );

        problem.ShouldNotBeNull();
        return problem.Code;
    }

    private Task<HttpResponseMessage> SendSignOutRequest(
        string? csrfCookie = "test-csrf-token",
        string? csrfHeader = "test-csrf-token",
        string? refreshCookie = "test-refresh-token"
    )
    {
        return SendCsrfProtectedRequest(SignOutUrl, csrfCookie, csrfHeader, refreshCookie);
    }

    private async Task<HttpResponseMessage> SendCsrfProtectedRequest(
        string url,
        string? csrfCookie,
        string? csrfHeader,
        string? refreshCookie
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative));

        if (csrfHeader is not null)
        {
            request.Headers.Add("X-CSRF-Token", csrfHeader);
        }

        List<string> cookies = [];
        if (csrfCookie is not null)
        {
            cookies.Add($"{CsrfCookieName}={csrfCookie}");
        }
        if (refreshCookie is not null)
        {
            cookies.Add($"{RefreshTokenCookieName}={refreshCookie}");
        }
        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies));
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private void AssertCookiesAreSetCorrectly(
        HttpResponseHeaders headers,
        AuthenticationCredentialsDto validAuthenticationCredentials
    )
    {
        Cookie accessCookie = GetCookie(headers, AccessTokenCookieName).ShouldNotBeNull();
        Cookie refreshCookie = GetCookie(headers, RefreshTokenCookieName).ShouldNotBeNull();
        Cookie csrfCookie = GetCookie(headers, CsrfCookieName).ShouldNotBeNull();
        Cookie[] allCookies = [accessCookie, refreshCookie, csrfCookie];

        accessCookie.Value.ShouldBe(validAuthenticationCredentials.AccessToken);
        accessCookie.Expires.ShouldBe(CurrentDateTimOffset.AddMinutes(20));

        refreshCookie.Value.ShouldBe(validAuthenticationCredentials.RefreshToken);
        refreshCookie.Path.ShouldBe("/auth");

        csrfCookie.Value.ShouldNotBeNullOrEmpty();
        csrfCookie.HttpOnly.ShouldBeFalse();

        foreach (var cookie in allCookies)
        {
            cookie.Secure.ShouldBeTrue();
            cookie.SameSite.ShouldBe(SameSiteMode.Strict);
        }
        foreach (var cookie in (Cookie[])[accessCookie, csrfCookie])
        {
            cookie.Path.ShouldBe("/");
        }
        foreach (var cookie in (Cookie[])[refreshCookie, csrfCookie])
        {
            cookie.Expires.ShouldBe(CurrentDateTimOffset.AddHours(8));
        }
        foreach (var cookie in (Cookie[])[accessCookie, refreshCookie])
        {
            cookie.HttpOnly.ShouldBeTrue();
        }
    }

    private static Cookie? GetCookie(HttpResponseHeaders headers, string cookieName)
    {
        var cookieString = headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.SingleOrDefault(x =>
                x.StartsWith($"{cookieName}=", StringComparison.InvariantCulture)
            )
            : null;
        return cookieString is not null ? Cookie.Parse(cookieString) : null;
    }

    private static void AssertCookiesDoNotExist(HttpResponseHeaders headers)
    {
        string[] cookiesNames = [AccessTokenCookieName, RefreshTokenCookieName, CsrfCookieName];
        foreach (var cookie in cookiesNames)
        {
            bool cookieExists = GetCookie(headers, cookie) is not null;
            cookieExists.ShouldBeFalse(
                $"The cookie [{cookie}] should not exist in the response headers."
            );
        }
    }

    private void AssertCookiesAreCleared(HttpResponseHeaders headers)
    {
        Cookie accessCookie = GetCookie(headers, AccessTokenCookieName).ShouldNotBeNull();
        Cookie refreshCookie = GetCookie(headers, RefreshTokenCookieName).ShouldNotBeNull();
        Cookie csrfCookie = GetCookie(headers, CsrfCookieName).ShouldNotBeNull();

        accessCookie.Value.ShouldBe(string.Empty);
        accessCookie.Path.ShouldBe("/");
        accessCookie.HttpOnly.ShouldBeTrue();

        refreshCookie.Value.ShouldBe(string.Empty);
        refreshCookie.Path.ShouldBe("/auth");
        refreshCookie.HttpOnly.ShouldBeTrue();

        csrfCookie.Value.ShouldBe(string.Empty);
        csrfCookie.Path.ShouldBe("/");
        csrfCookie.HttpOnly.ShouldBeFalse();

        foreach (var cookie in (Cookie[])[accessCookie, refreshCookie, csrfCookie])
        {
            cookie.Secure.ShouldBeTrue();
            cookie.SameSite.ShouldBe(SameSiteMode.Strict);
            cookie.Expires.ShouldBe(CurrentDateTimOffset.AddDays(-1));
        }
    }

    private sealed class MultiFactorAuthenticationSetupDtoFaker
        : Faker<MultiFactorAuthenticationSetupDto>
    {
        public MultiFactorAuthenticationSetupDtoFaker()
        {
            UseSeed(66);
            RuleFor(
                x => x.OtpAuthUri,
                f => new Uri(
                    $"otpauth://totp/example:{f.Internet.Email()}?secret={f.Random.AlphaNumeric(32)}&issuer=Example"
                )
            );

            RuleFor(x => x.AuthenticationSession, f => f.Random.Guid().ToString());
        }
    }
}
