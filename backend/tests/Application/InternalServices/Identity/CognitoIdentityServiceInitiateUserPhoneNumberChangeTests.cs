using System.Net;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using SendSmsVerificationCodeResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.SendSmsVerificationCodeError>;

namespace UKPS.Api.Tests.Application.InternalServices.Identity;

public sealed class CognitoIdentityServiceInitiateUserPhoneNumberChangeTests
{
    private readonly IAmazonCognitoIdentityProvider _cognito =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly IAmazonCognitoIdentityProvider _cognitoWithoutRetries =
        Substitute.For<IAmazonCognitoIdentityProvider>();
    private readonly CognitoIdentityService _service;

    public CognitoIdentityServiceInitiateUserPhoneNumberChangeTests()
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
    public async Task InitiateUserPhoneNumberChange_ShouldOnlyUseTheNoRetryClient()
    {
        var result = await InitiateUserPhoneNumberChange();

        result.IsErr.ShouldBeFalse();
        await ShouldHaveAttempted(1);
        _cognito.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenThrottled_ShouldReturnTooManyRequests()
    {
        MockUpdate()
            .ThrowsAsync(
                new TooManyRequestsException(
                    "error",
                    null,
                    ErrorType.Unknown,
                    "TooManyRequestsException",
                    "request-id",
                    HttpStatusCode.TooManyRequests
                )
            );

        var result = await InitiateUserPhoneNumberChange();

        result.ShouldBeError().ShouldBeOfType<SendSmsVerificationCodeError.TooManyRequests>();
        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenLimitExceeded_ShouldReturnTooManyRequests()
    {
        MockUpdate()
            .ThrowsAsync(
                new LimitExceededException(
                    "error",
                    null,
                    ErrorType.Unknown,
                    "LimitExceededException",
                    "request-id",
                    HttpStatusCode.BadRequest
                )
            );

        var result = await InitiateUserPhoneNumberChange();

        result.ShouldBeError().ShouldBeOfType<SendSmsVerificationCodeError.TooManyRequests>();
        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenCodeDeliveryRejected_ShouldReturnCodeDeliveryFailed()
    {
        MockUpdate()
            .ThrowsAsync(
                new CodeDeliveryFailureException(
                    "error",
                    null,
                    ErrorType.Unknown,
                    "CodeDeliveryFailureException",
                    "request-id",
                    HttpStatusCode.BadRequest
                )
            );

        var result = await InitiateUserPhoneNumberChange();

        result.ShouldBeError().ShouldBeOfType<SendSmsVerificationCodeError.CodeDeliveryFailed>();
        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenParameterRejected_ShouldReturnCodeDeliveryFailed()
    {
        MockUpdate()
            .ThrowsAsync(
                new InvalidParameterException(
                    "error",
                    null,
                    ErrorType.Unknown,
                    "InvalidParameterException",
                    "request-id",
                    HttpStatusCode.BadRequest
                )
            );

        var result = await InitiateUserPhoneNumberChange();

        result.ShouldBeError().ShouldBeOfType<SendSmsVerificationCodeError.CodeDeliveryFailed>();
        await ShouldHaveAttempted(1);
    }

    // Cognito may have sent a code, so the caller must not give back the step-up token.
    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenCognitoServerError_ShouldThrow()
    {
        MockUpdate()
            .ThrowsAsync(
                new InternalErrorException(
                    "error",
                    null,
                    ErrorType.Unknown,
                    "InternalErrorException",
                    "request-id",
                    HttpStatusCode.InternalServerError
                )
            );

        await Should.ThrowAsync<InternalErrorException>(InitiateUserPhoneNumberChange);

        await ShouldHaveAttempted(1);
    }

    [Fact]
    public async Task InitiateUserPhoneNumberChange_WhenOutcomeUnknown_ShouldThrowWithoutRetrying()
    {
        MockUpdate().ThrowsAsync(new HttpRequestException("connection reset"));

        await Should.ThrowAsync<HttpRequestException>(InitiateUserPhoneNumberChange);

        await ShouldHaveAttempted(1);
    }

    private Task<SendSmsVerificationCodeResult> InitiateUserPhoneNumberChange() =>
        _service.InitiateUserPhoneNumberChange(
            CognitoUsername.GenerateNew(),
            "+447700900123",
            TestContext.Current.CancellationToken
        );

    private Task<AdminUpdateUserAttributesResponse> MockUpdate() =>
        _cognitoWithoutRetries.AdminUpdateUserAttributesAsync(
            Arg.Any<AdminUpdateUserAttributesRequest>(),
            Arg.Any<CancellationToken>()
        );

    private Task<AdminUpdateUserAttributesResponse> ShouldHaveAttempted(int times) =>
        _cognitoWithoutRetries
            .Received(times)
            .AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            );
}
