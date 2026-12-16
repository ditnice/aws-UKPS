using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using ChangePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.ChangePasswordError>;

namespace UKPS.Api.Tests.Application.InternalServices.Identity;

public sealed class CognitoIdentityServiceChangePasswordTests
{
    private readonly IAmazonCognitoIdentityProvider _cognito =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly IAmazonCognitoIdentityProvider _cognitoWithoutRetries =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly CognitoIdentityService _service;

    public CognitoIdentityServiceChangePasswordTests()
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
    }

    [Fact]
    public async Task ChangePassword_ShouldOnlyUseTheNoRetryClient()
    {
        var result = await ChangePassword();

        result.IsErr.ShouldBeFalse();
        await ShouldHaveAttempted(1);
        _cognito.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangePassword_WhenThrottled_ShouldNotRetry()
    {
        MockChangePassword().ThrowsAsync(new TooManyRequestsException("throttled"));

        var result = await ChangePassword();

        result.ShouldBeError().ShouldBeOfType<ChangePasswordError.TooManyRequests>();
        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task ChangePassword_WhenAttemptLimitExceeded_ShouldNotRetry()
    {
        MockChangePassword().ThrowsAsync(new LimitExceededException("limit"));

        var result = await ChangePassword();

        result.ShouldBeError().ShouldBeOfType<ChangePasswordError.TooManyRequests>();
        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task ChangePassword_WhenOutcomeUnknown_ShouldNotRetry()
    {
        MockChangePassword().ThrowsAsync(new HttpRequestException("connection reset"));

        await Should.ThrowAsync<HttpRequestException>(ChangePassword);

        await ShouldHaveAttempted(1);
    }

    private Task<ChangePasswordResult> ChangePassword() =>
        _service.ChangePassword(
            "access-token",
            "current-password",
            "new-password",
            TestContext.Current.CancellationToken
        );

    private Task<ChangePasswordResponse> MockChangePassword() =>
        _cognitoWithoutRetries.ChangePasswordAsync(
            Arg.Any<ChangePasswordRequest>(),
            Arg.Any<CancellationToken>()
        );

    private Task<ChangePasswordResponse> ShouldHaveAttempted(int times) =>
        _cognitoWithoutRetries
            .Received(times)
            .ChangePasswordAsync(Arg.Any<ChangePasswordRequest>(), Arg.Any<CancellationToken>());
}
