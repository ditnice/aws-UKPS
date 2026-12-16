using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.Tests.Application.InternalServices.Identity;

public sealed class CognitoIdentityServiceChangePasswordTests
{
    [Fact]
    public async Task ChangePassword_ShouldOnlyUseTheNoRetryClient()
    {
        var cognito = Substitute.For<IAmazonCognitoIdentityProvider>();
        var cognitoWithoutRetries = Substitute.For<IAmazonCognitoIdentityProvider>();
        var service = new CognitoIdentityService(
            cognito,
            cognitoWithoutRetries,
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

        var result = await service.ChangePassword(
            "access-token",
            "current-password",
            "new-password",
            TestContext.Current.CancellationToken
        );

        result.IsErr.ShouldBeFalse();
        await cognitoWithoutRetries
            .Received(1)
            .ChangePasswordAsync(Arg.Any<ChangePasswordRequest>(), Arg.Any<CancellationToken>());
        cognito.ReceivedCalls().ShouldBeEmpty();
    }
}
