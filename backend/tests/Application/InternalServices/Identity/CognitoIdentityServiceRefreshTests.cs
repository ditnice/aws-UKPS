using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Tests.Utilities.AssertionHelpers;

namespace UKPS.Api.Tests.Application.InternalServices.Identity;

public sealed class CognitoIdentityServiceRefreshTests
{
    private readonly IAmazonCognitoIdentityProvider _cognito =
        Substitute.For<IAmazonCognitoIdentityProvider>();

    private readonly CognitoIdentityService _service;

    public CognitoIdentityServiceRefreshTests()
    {
        _service = new CognitoIdentityService(
            _cognito,
            Substitute.For<IAmazonCognitoIdentityProvider>(),
            Options.Create(
                new CognitoOptions
                {
                    ClientId = "client-id",
                    ClientSecret = "client-secret",
                    Region = "eu-west-2",
                    UserPoolId = "user-pool-id",
                }
            ),
            NullLogger<CognitoIdentityService>.Instance
        );
    }

    [Fact]
    public async Task RefreshAuthenticationToken_ShouldNotLetTheCallerCancelTheCognitoCall()
    {
        CancellationToken cognitoToken = default;
        _cognito
            .GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Do<CancellationToken>(token => cognitoToken = token)
            )
            .Returns(
                new GetTokensFromRefreshTokenResponse
                {
                    AuthenticationResult = new AuthenticationResultType
                    {
                        AccessToken = "access-token",
                        RefreshToken = "rotated-refresh-token",
                    },
                }
            );
        using var caller = new CancellationTokenSource();

        await _service.RefreshAuthenticationToken("refresh-token", caller.Token);
        await caller.CancelAsync();

        cognitoToken.CanBeCanceled.ShouldBeTrue();
        cognitoToken.ShouldNotBe(caller.Token);
        cognitoToken.IsCancellationRequested.ShouldBeFalse();
    }

    [Fact]
    public async Task RefreshAuthenticationToken_WhenTheCognitoCallTimesOut_ShouldReturnUnavailable()
    {
        _cognito
            .GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TaskCanceledException());

        var result = await _service.RefreshAuthenticationToken(
            "refresh-token",
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<RefreshAuthenticationTokenError.Unavailable>();
    }
}
