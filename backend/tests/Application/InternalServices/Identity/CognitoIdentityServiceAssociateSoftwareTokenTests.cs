using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.Tests.Application.InternalServices.Identity;

public sealed class CognitoIdentityServiceAssociateSoftwareTokenTests
{
    private readonly IAmazonCognitoIdentityProvider _cognito =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly IAmazonCognitoIdentityProvider _cognitoWithoutRetries =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly CognitoIdentityService _service;

    public CognitoIdentityServiceAssociateSoftwareTokenTests()
    {
        _service = new CognitoIdentityService(
            _cognito,
            _cognitoWithoutRetries,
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
        _cognito
            .AssociateSoftwareTokenAsync(
                Arg.Any<AssociateSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new AssociateSoftwareTokenResponse { SecretCode = "verysecretsecretcode" });
        _cognitoWithoutRetries
            .AssociateSoftwareTokenAsync(
                Arg.Any<AssociateSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new AssociateSoftwareTokenResponse { SecretCode = "verysecretsecretcode" });
    }

    [Fact]
    public async Task AssociateSoftwareToken_WithAccessToken_ShouldOnlyUseTheNoRetryClient()
    {
        await _service.AssociateSoftwareToken(
            new SessionIdentifier.AccessToken("access-token"),
            TestContext.Current.CancellationToken
        );

        await _cognitoWithoutRetries
            .Received(1)
            .AssociateSoftwareTokenAsync(
                Arg.Is<AssociateSoftwareTokenRequest>(r => r.AccessToken == "access-token"),
                Arg.Any<CancellationToken>()
            );
        _cognito.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task AssociateSoftwareToken_WithSession_ShouldUseTheRetryingClient()
    {
        await _service.AssociateSoftwareToken(
            new SessionIdentifier.AuthenticationSession("session"),
            TestContext.Current.CancellationToken
        );

        await _cognito
            .Received(1)
            .AssociateSoftwareTokenAsync(
                Arg.Is<AssociateSoftwareTokenRequest>(r => r.Session == "session"),
                Arg.Any<CancellationToken>()
            );
        _cognitoWithoutRetries.ReceivedCalls().ShouldBeEmpty();
    }
}
