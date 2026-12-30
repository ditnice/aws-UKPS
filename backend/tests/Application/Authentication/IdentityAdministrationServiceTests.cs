using System.Net;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Authentication.SecurityNotification;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Dtos;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Application.Users;
using UKPS.Api.Tests.Utilities;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using ChangePasswordResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.InternalServices.Identity.ChangePasswordError>;
using InitiateSmsMfaUpdateResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.InitiateSmsMfaUpdateError>;
using ResendSetupTokenResult = UKPS.Api.Application.Common.Result<
    System.Guid,
    UKPS.Api.Application.Authentication.Errors.ResendSetupTokenError
>;
using SetupSmsMfaResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.SmsMultiFactorAuthenticationSetupDto,
    UKPS.Api.Application.Authentication.Errors.SetupSmsMfaError
>;
using SetupTokenValidationResult = UKPS.Api.Application.Common.Result<UKPS.Api.Application.Authentication.Errors.SetupTokenValidationError>;
using UserSetupResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.UserSetupDto,
    UKPS.Api.Application.Authentication.Errors.UserSetupError
>;
using VerifySmsMultiFactorAuthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.VerifyMultiFactorAuthenticationError
>;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class IdentityAdministrationServiceTests : DatabaseTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private string TestUserPassword => _harness.Cognito.TestUser.Password!;
    private readonly IServiceTestHarness<IIdentityAdministrationService> _harness;
    private readonly DateTime _testTime = new DateTime(2022, 10, 11, 12, 14, 48, DateTimeKind.Utc);
    private readonly string _currentUser = "test.user@email.com";
    private readonly User _creator = new UserFaker().Generate();
    private readonly ISetupLinkCreator _setupLinkCreator = Substitute.For<ISetupLinkCreator>();
    private const string StepUpToken = "the-token";
    private readonly ConsumedStepUpToken _consumedStepUpToken;
    private readonly IReauthenticationService _reauthenticationService =
        Substitute.For<IReauthenticationService>();

    private TimeSpan _testExpiryTokenTime = TimeSpan.FromMinutes(15);
    private readonly SetupUserCommand _validSetupUserCommand = new()
    {
        SetupToken = Guid.CreateVersion7(),
        NewPassword = "9U26=e6p9g[R",
    };

    public IdentityAdministrationServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _consumedStepUpToken = new ConsumedStepUpToken(
            userId: 1,
            tokenHash: "hash",
            expiresAt: _testTime.AddMinutes(5),
            tokensValidAfter: null
        );
        _reauthenticationService
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>())
            .Returns(_consumedStepUpToken);
        _reauthenticationService.RestoreStepUpToken(_consumedStepUpToken).Returns(true);
        _harness = CreateTestHarness();
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await AddEntity(_creator, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(14, true)]
    [InlineData(16, false)]
    [InlineData(30, false)]
    public async Task Validate_WhenSetupTokenAgeExceedsExpirationLimit_ReturnsExpiredError(
        int minutesInThePast,
        bool expectToPassValidation
    )
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: minutesInThePast
        );

        SetupTokenValidationResult result = await _harness.Service.Validate(
            entity.SetupToken,
            TestContext.Current.CancellationToken
        );

        if (expectToPassValidation)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<SetupTokenValidationError.Expired>();
        }
    }

    [Fact]
    public async Task Validate_WhenNoUserOnboardingRecordExistsInTheDatabase_ReturnsDoesNotExistError()
    {
        Guid noneExistentToken = Guid.CreateVersion7();
        SetupTokenValidationResult result = await _harness.Service.Validate(
            noneExistentToken,
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<SetupTokenValidationError.DoesNotExist>();
    }

    [Fact]
    public async Task Validate_WhenReferencingASetupTokenThatWasCreatedInTheFuture_ShouldThrowArgumentException()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: -10
        );

        Func<Task<SetupTokenValidationResult>> act = () =>
            _harness.Service.Validate(entity.SetupToken, TestContext.Current.CancellationToken);

        await act.ShouldThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Validate_WhenReferencingASetupTokenThatHasAlreadyBeenConsumed_ReturnsConsumedError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: 15,
            consumedMinutesInThePast: 0
        );

        var futureHarness = _harness.UpdateCurrentTime(_testTime + TimeSpan.FromMinutes(5));

        SetupTokenValidationResult validationResult = await futureHarness.Service.Validate(
            entity.SetupToken,
            TestContext.Current.CancellationToken
        );
        validationResult.ShouldBeError().ShouldBeOfType<SetupTokenValidationError.Consumed>();
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupTokenHasExpired_ShouldSucceedAndEmailANewSetupLink()
    {
        var testLink = new Uri("https://example.com/setup");
        _setupLinkCreator.GetSetupLink(Arg.Any<Guid>()).Returns(testLink);

        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 16);
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding + 1);
        UserSignUpRequestEmail email = _harness
            .Emails.Sent.Last()
            .ShouldBeOfType<UserSignUpRequestEmail>();
        email.Link.ShouldBe(testLink);
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupWithSelfSignUp_ShouldSucceedAndEmailANewSetupLink()
    {
        var testLink = new Uri("https://example.com/setup");
        _setupLinkCreator.GetSetupLink(Arg.Any<Guid>()).Returns(testLink);

        UserOnboardingRecord entity = await OnboardUserViaSelfSignUpFlow();
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding + 1);
        UserMembershipRequestApprovedNotificationEmail email = _harness
            .Emails.Sent.Last()
            .ShouldBeOfType<UserMembershipRequestApprovedNotificationEmail>();
        email.Link.ShouldBe(testLink);
    }

    [Fact]
    public async Task ResendSetupToken_ShouldNotSendTheEmailWithTheRequestsCancellationToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 16);
        using var request = new CancellationTokenSource();
        _harness.Emails.Mock.ClearReceivedCalls();

        await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            request.Token
        );

        await _harness
            .Emails.Mock.Received(1)
            .SendEmail(Arg.Any<SendEmailCommand>(), CancellationToken.None);
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupTokenHasExpired_ShouldReplaceItWithANewToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 16);

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();

        AppDbContext context = _harness.GetClearedContext();

        bool oldTokenStillExists = await context.UserOnboardingRecords.AnyAsync(
            x => x.SetupToken == entity.SetupToken,
            TestContext.Current.CancellationToken
        );
        oldTokenStillExists.ShouldBeFalse();

        UserOnboardingRecord? newRecord = await context.UserOnboardingRecords.FirstOrDefaultAsync(
            x => x.ResultingUserId == entity.ResultingUserId,
            TestContext.Current.CancellationToken
        );
        newRecord.ShouldNotBeNull();
        newRecord.SetupToken.ShouldNotBe(entity.SetupToken);
        newRecord.CreatedAt.ShouldBe(_testTime);
        newRecord.ConsumedAt.ShouldBeNull();
        newRecord.ResendCount.ShouldBe(1);
        newRecord.CreatedByUserId.ShouldBe(entity.CreatedByUserId);
        newRecord.ResultingUserId.ShouldBe(entity.ResultingUserId);
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupTokenIsStillValid_ShouldStillSucceed()
    {
        var testLink = new Uri("https://example.com/setup");
        _setupLinkCreator.GetSetupLink(Arg.Any<Guid>()).Returns(testLink);

        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 5);
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding + 1);
    }

    [Fact]
    public async Task ResendSetupToken_WhenCalledThreeTimes_ShouldSucceedEachTime()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 5);
        Guid currentToken = entity.SetupToken;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
                new ResendSetupTokenCommand() { SetupToken = currentToken },
                TestContext.Current.CancellationToken
            );
            result.ShouldBeSuccess();

            UserOnboardingRecord newRecord =
                await _harness
                    .GetClearedContext()
                    .UserOnboardingRecords.FirstOrDefaultAsync(
                        x => x.ResultingUserId == entity.ResultingUserId,
                        TestContext.Current.CancellationToken
                    )
                ?? throw new InvalidOperationException("Expected a replacement record.");
            newRecord.ResendCount.ShouldBe(attempt);
            currentToken = newRecord.SetupToken;
        }
    }

    [Fact]
    public async Task ResendSetupToken_WhenCalledAFourthTime_ShouldReturnTooManyAttemptsError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 5);
        Guid currentToken = entity.SetupToken;

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
                new ResendSetupTokenCommand() { SetupToken = currentToken },
                TestContext.Current.CancellationToken
            );
            result.ShouldBeSuccess();

            UserOnboardingRecord newRecord =
                await _harness
                    .GetClearedContext()
                    .UserOnboardingRecords.FirstOrDefaultAsync(
                        x => x.ResultingUserId == entity.ResultingUserId,
                        TestContext.Current.CancellationToken
                    )
                ?? throw new InvalidOperationException("Expected a replacement record.");
            currentToken = newRecord.SetupToken;
        }

        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ResendSetupTokenResult fourthAttemptResult = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = currentToken },
            TestContext.Current.CancellationToken
        );

        fourthAttemptResult.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.TooManyAttempts>();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar);
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupTokenHasAlreadyBeenConsumed_ShouldReturnConsumedError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: 15,
            consumedMinutesInThePast: 0
        );
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        var futureHarness = _harness.UpdateCurrentTime(_testTime + TimeSpan.FromMinutes(5));

        ResendSetupTokenResult result = await futureHarness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.Consumed>();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding);
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupIsInProgress_ShouldReturnConsumedErrorAndKeepTheToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        await _harness
            .GetClearedContext()
            .UserOnboardingRecords.Where(x => x.SetupToken == entity.SetupToken)
            .ExecuteUpdateAsync(
                x =>
                    x.SetProperty(
                        r => r.ConsumptionState,
                        UserOnboardingRecord.SetupTokenConsumptionState.InProgress
                    ),
                Ct
            );

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.Consumed>();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding);
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(
                x => x.ResultingUserId == entity.ResultingUserId,
                Ct
            );
        record.SetupToken.ShouldBe(entity.SetupToken);
        record.ConsumptionState.ShouldBe(
            UserOnboardingRecord.SetupTokenConsumptionState.InProgress
        );
    }

    [Fact]
    public async Task ResendSetupToken_WhenAnotherResendWinsTheRace_ShouldReturnDoesNotExistError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        var command = new ResendSetupTokenCommand() { SetupToken = entity.SetupToken };
        var interceptor = new TransactionInterceptor
        {
            BeforeStart = async () =>
                (await _harness.Service.ResendSetupToken(command, Ct)).ShouldBeSuccess(),
        };
        await using AppDbContext context = Fixture.CreateContext(interceptor);
        var harness = CreateTestHarness(context);

        ResendSetupTokenResult result = await harness.Service.ResendSetupToken(command, Ct);

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.DoesNotExist>();
        harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendSetupToken_WhenSetupWinsTheRace_ShouldReturnConsumedError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        var interceptor = new TransactionInterceptor
        {
            BeforeStart = () =>
                Context
                    .UserOnboardingRecords.Where(x => x.SetupToken == entity.SetupToken)
                    .ExecuteUpdateAsync(
                        x =>
                            x.SetProperty(
                                r => r.ConsumptionState,
                                UserOnboardingRecord.SetupTokenConsumptionState.InProgress
                            ),
                        Ct
                    ),
        };
        await using AppDbContext context = Fixture.CreateContext(interceptor);
        var harness = CreateTestHarness(context);

        ResendSetupTokenResult result = await harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.Consumed>();
        harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendSetupToken_WhenNoUserOnboardingRecordExistsInTheDatabase_ReturnsDoesNotExistError()
    {
        Guid noneExistentToken = Guid.CreateVersion7();

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = noneExistentToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.DoesNotExist>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendSetupToken_WhenIdentifiedByCorrelationId_ShouldSucceedAndReplaceItWithANewToken()
    {
        // A freshly-onboarded record has no CorrelationId yet - it's only
        // populated once a record has been through its first resend - so we
        // resend once by SetupToken first to obtain one to resend by.
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 16);
        ResendSetupTokenResult firstResendResult = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );
        Guid firstCorrelationId = firstResendResult.ShouldBeSuccess();

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { CorrelationId = firstCorrelationId },
            TestContext.Current.CancellationToken
        );

        Guid secondCorrelationId = result.ShouldBeSuccess();
        secondCorrelationId.ShouldNotBe(firstCorrelationId);

        UserOnboardingRecord? newRecord = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.FirstOrDefaultAsync(
                x => x.ResultingUserId == entity.ResultingUserId,
                TestContext.Current.CancellationToken
            );
        newRecord.ShouldNotBeNull();
        newRecord.CorrelationId.ShouldBe(secondCorrelationId);
        newRecord.SetupToken.ShouldNotBe(entity.SetupToken);
        newRecord.ResendCount.ShouldBe(2);
    }

    [Fact]
    public async Task ResendSetupToken_WhenIdentifiedByCorrelationId_ShouldSucceedAndEmailANewSetupLink()
    {
        _setupLinkCreator
            .GetSetupLink(Arg.Any<Guid>())
            .Returns(callInfo => new Uri($"https://example.com/setup/{callInfo.Arg<Guid>()}"));

        // A freshly-onboarded record has no CorrelationId yet - it's only
        // populated once a record has been through its first resend - so we
        // resend once by SetupToken first to obtain one to resend by.
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 16);
        ResendSetupTokenResult firstResendResult = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { SetupToken = entity.SetupToken },
            TestContext.Current.CancellationToken
        );
        Guid firstCorrelationId = firstResendResult.ShouldBeSuccess();
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { CorrelationId = firstCorrelationId },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar + 1);

        UserOnboardingRecord newRecord =
            await _harness
                .GetClearedContext()
                .UserOnboardingRecords.FirstOrDefaultAsync(
                    x => x.ResultingUserId == entity.ResultingUserId,
                    TestContext.Current.CancellationToken
                )
            ?? throw new InvalidOperationException("Expected a replacement record.");

        UserSignUpRequestEmail email = _harness
            .Emails.Sent.Last()
            .ShouldBeOfType<UserSignUpRequestEmail>();
        email.Link.ShouldBe(new Uri($"https://example.com/setup/{newRecord.SetupToken}"));
    }

    [Fact]
    public async Task ResendSetupToken_WhenCorrelationIdDoesNotExist_ReturnsDoesNotExistError()
    {
        Guid nonExistentCorrelationId = Guid.CreateVersion7();

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand() { CorrelationId = nonExistentCorrelationId },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.DoesNotExist>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendSetupToken_WhenNeitherSetupTokenNorCorrelationIdIsSupplied_ReturnsInvalidRequestError()
    {
        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand(),
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.InvalidTokenCombination>();
        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResendSetupToken_WhenBothSetupTokenAndCorrelationIdAreSupplied_ReturnsInvalidRequestError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 5);
        int emailsSentDuringOnboarding = _harness.Emails.Sent.Count;

        ResendSetupTokenResult result = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand()
            {
                SetupToken = entity.SetupToken,
                CorrelationId = Guid.CreateVersion7(),
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.InvalidTokenCombination>();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentDuringOnboarding);
    }

    [Theory]
    [InlineData(5, true)]
    [InlineData(14, true)]
    [InlineData(16, false)]
    [InlineData(30, false)]
    public async Task SetupUser_WhenSetupTokenAgeExceedsExpirationLimit_ReturnsExpiredError(
        int minutesInThePast,
        bool expectToPassValidation
    )
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: minutesInThePast
        );

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            TestContext.Current.CancellationToken
        );

        if (expectToPassValidation)
        {
            result.ShouldBeSuccess();
        }
        else
        {
            result.ShouldBeError().ShouldBeOfType<UserSetupError.Expired>();
        }
    }

    [Fact]
    public async Task SetupUser_WhenProvidingInvalidPassword_ShouldReturnInvalidPasswordError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 15);

        UserSetupResult validationResult = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
                NewPassword = _harness.Cognito.InvalidPassword,
            },
            TestContext.Current.CancellationToken
        );
        validationResult.ShouldBeError().ShouldBeOfType<UserSetupError.InvalidPassword>();
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldMarkEmailAsVerified()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        CognitoUsername cognitoUsername = await GetCognitoUsername(entity);
        _harness.Cognito.GetUser(cognitoUsername).ShouldNotBeNull().EmailVerified.ShouldBeFalse();

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        _harness.Cognito.GetUser(cognitoUsername).ShouldNotBeNull().EmailVerified.ShouldBeTrue();
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldRecordPasswordChange()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        result.ShouldBeSuccess();
        (
            await _harness
                .GetClearedContext()
                .Users.SingleAsync(x => x.OnboardingRecord!.SetupToken == entity.SetupToken, Ct)
        ).PasswordChangedAt.ShouldBe(_testTime);
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldReturnWorkEmail()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        User user = await _harness
            .GetClearedContext()
            .Users.SingleAsync(x => x.OnboardingRecord!.SetupToken == entity.SetupToken, Ct);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        result.ShouldBeSuccess().WorkEmail.ShouldBe(user.WorkEmail);
    }

    [Fact]
    public async Task SetupUser_WhenProvidingInvalidPassword_ShouldNotMarkEmailAsVerified()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);
        CognitoUsername cognitoUsername = await GetCognitoUsername(entity);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
                NewPassword = _harness.Cognito.InvalidPassword,
            },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeError().ShouldBeOfType<UserSetupError.InvalidPassword>();
        _harness.Cognito.GetUser(cognitoUsername).ShouldNotBeNull().EmailVerified.ShouldBeFalse();
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldConsumeSetupToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        result.ShouldBeSuccess();
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(x => x.SetupToken == entity.SetupToken, Ct);
        record.ConsumedAt.ShouldBe(_testTime);
    }

    [Fact]
    public async Task SetupUser_WhenProvidingInvalidPassword_ShouldNotConsumeSetupToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
                NewPassword = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        UserSetupResult retry = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );
        retry.ShouldBeSuccess();
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldNotStartAuthentication()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SetupUser_WhenProvidingInvalidPassword_ShouldReleaseSetupTokenClaim()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
                NewPassword = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<UserSetupError.InvalidPassword>();
        await AssertSetupTokenIsUnused(entity.SetupToken);
    }

    public static TheoryData<Exception> DefinitePasswordUpdateFailures =>
        [
            new InvalidParameterException("Invalid parameter"),
            new NotAuthorizedException("Not authorised"),
            new PasswordHistoryPolicyViolationException("Password already used"),
            new ResourceNotFoundException("User pool not found"),
            new TooManyRequestsException("Throttled"),
            new UserNotFoundException("User not found"),
        ];

    public static TheoryData<Exception> AmbiguousPasswordUpdateFailures =>
        [
            new InternalErrorException("Cognito unavailable"),
            new HttpRequestException("Connection lost"),
            new TaskCanceledException("Timed out"),
        ];

    [Theory]
    [MemberData(nameof(DefinitePasswordUpdateFailures))]
    public async Task SetupUser_WhenPasswordUpdateDefinitelyFailed_ShouldReleaseSetupTokenClaimAndRethrow(
        Exception exception
    )
    {
        ArgumentNullException.ThrowIfNull(exception);
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        _harness
            .Cognito.Mock.AdminSetUserPasswordAsync(
                Arg.Any<AdminSetUserPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(exception);

        Func<Task<UserSetupResult>> act = () =>
            _harness.Service.SetupUser(
                _validSetupUserCommand with
                {
                    SetupToken = entity.SetupToken,
                },
                Ct
            );

        (await act.ShouldThrowAsync<Exception>()).ShouldBeOfType(exception.GetType());
        await AssertSetupTokenIsUnused(entity.SetupToken);
    }

    [Theory]
    [MemberData(nameof(AmbiguousPasswordUpdateFailures))]
    public async Task SetupUser_WhenPasswordUpdateMayHaveSucceeded_ShouldKeepSetupTokenClaimAndRethrow(
        Exception exception
    )
    {
        ArgumentNullException.ThrowIfNull(exception);
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        _harness
            .Cognito.Mock.AdminSetUserPasswordAsync(
                Arg.Any<AdminSetUserPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(exception);

        Func<Task<UserSetupResult>> act = () =>
            _harness.Service.SetupUser(
                _validSetupUserCommand with
                {
                    SetupToken = entity.SetupToken,
                },
                Ct
            );

        (await act.ShouldThrowAsync<Exception>()).ShouldBeOfType(exception.GetType());
        await AssertSetupTokenIsInProgress(entity.SetupToken);
    }

    [Fact]
    public async Task SetupUser_WhenMarkingEmailAsVerifiedThrows_ShouldStillSucceedAndConsumeSetupToken()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        _harness
            .Cognito.Mock.AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InternalErrorException("Cognito unavailable"));

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        result.ShouldBeSuccess();
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(x => x.SetupToken == entity.SetupToken, Ct);
        record.ConsumptionState.ShouldBe(UserOnboardingRecord.SetupTokenConsumptionState.Consumed);
        record.ConsumedAt.ShouldBe(_testTime);
    }

    [Fact]
    public async Task SetupUser_WhenSuccessful_ShouldNotPassRequestCancellationToCognito()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(createdMinutesInThePast: 10);

        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            Ct
        );

        result.ShouldBeSuccess();
        await _harness
            .Cognito.Mock.Received(1)
            .AdminSetUserPasswordAsync(
                Arg.Any<AdminSetUserPasswordRequest>(),
                CancellationToken.None
            );
        await _harness
            .Cognito.Mock.Received(1)
            .AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                CancellationToken.None
            );
    }

    private async Task AssertSetupTokenIsInProgress(Guid setupToken)
    {
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(x => x.SetupToken == setupToken, Ct);

        record.ConsumptionState.ShouldBe(
            UserOnboardingRecord.SetupTokenConsumptionState.InProgress
        );
        record.ConsumedAt.ShouldBeNull();
    }

    private async Task AssertSetupTokenIsUnused(Guid setupToken)
    {
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.SingleAsync(x => x.SetupToken == setupToken, Ct);

        record.ConsumptionState.ShouldBe(UserOnboardingRecord.SetupTokenConsumptionState.Unused);
        record.ConsumedAt.ShouldBeNull();
    }

    [Fact]
    public async Task SetupUser_WhenNoUserOnboardingRecordExistsInTheDatabase_ReturnsDoesNotExistError()
    {
        Guid noneExistentToken = Guid.CreateVersion7();
        UserSetupResult result = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = noneExistentToken,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<UserSetupError.DoesNotExist>();
    }

    [Fact]
    public async Task SetupUser_WhenReferencingASetupTokenThatWasCreatedInTheFuture_ShouldThrowArgumentException()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: -10
        );

        Func<Task<UserSetupResult>> act = () =>
            _harness.Service.SetupUser(
                _validSetupUserCommand with
                {
                    SetupToken = entity.SetupToken,
                },
                TestContext.Current.CancellationToken
            );

        await act.ShouldThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SetupUser_WhenReferencingASetupTokenThatHasAlreadyBeenConsumed_ReturnsConsumedError()
    {
        UserOnboardingRecord entity = await CreateUserOnboardingRecord(
            createdMinutesInThePast: 15,
            consumedMinutesInThePast: 0
        );

        var futureHarness = _harness.UpdateCurrentTime(_testTime + TimeSpan.FromMinutes(5));

        UserSetupResult validationResult = await futureHarness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = entity.SetupToken,
            },
            TestContext.Current.CancellationToken
        );
        validationResult.ShouldBeError().ShouldBeOfType<UserSetupError.Consumed>();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenWorkEmailDoesNotExist_ReturnsUnauthorisedError()
    {
        await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = "unknown.user@example.com",
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<SetupSmsMfaError.Unauthorised>();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenPhoneNumberIsInvalid_ReturnsInvalidPhoneNumberError()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "not-a-phone-number",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<SetupSmsMfaError.InvalidPhoneNumber>();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenValid_ReturnsAuthenticationSession()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeSuccess().AuthenticationSession.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenPasswordIsIncorrect_ReturnsUnauthorisedWithoutMakingChanges()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<SetupSmsMfaError.Unauthorised>();
        GetMfaPreferenceRequests().ShouldBeEmpty();
        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.ResultingUser != null && x.ResultingUser.WorkEmail == workEmail,
                Ct
            );
        record.SmsSetupAttemptCount.ShouldBe(0);
    }

    [Fact]
    public async Task SetupSmsMfa_WhenPhoneNumberIsAlreadyVerified_ReturnsPhoneNumberAlreadyVerifiedWithoutMakingChanges()
    {
        var (setupToken, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        _harness.Cognito.SetPhoneNumber(userIdentityId, "+447400000001");
        _harness.Cognito.MarkPhoneNumberAsVerified(userIdentityId);
        await FinaliseUserSetup(setupToken);

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<SetupSmsMfaError.PhoneNumberAlreadyVerified>();
        GetMfaPreferenceRequests().ShouldBeEmpty();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenSetupIsCompleteWithoutVerifiedPhoneNumber_ReturnsAlreadyCompletedWithoutMakingChanges()
    {
        var (setupToken, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        await FinaliseUserSetup(setupToken);

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<SetupSmsMfaError.AlreadyCompleted>();
        GetMfaPreferenceRequests().ShouldBeEmpty();
        _harness.Cognito.HasPhoneNumber(userIdentityId).ShouldBeFalse();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenMfaWasReset_ShouldAllowRetryAndCompletionThenBlockFurtherSetup()
    {
        var (setupToken, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        await FinaliseUserSetup(setupToken);
        await _harness.GetClearedContext().MarkMfaResetPending(await GetUserId(userIdentityId), Ct);
        var command = new SetupSmsMfaCommand
        {
            WorkEmail = workEmail,
            PhoneNumber = "07400123456",
            Password = _validSetupUserCommand.NewPassword,
        };

        (await _harness.Service.SetupSmsMfa(command, Ct)).ShouldBeSuccess();
        var laterHarness = _harness.UpdateCurrentTime(_testTime + TimeSpan.FromHours(1));
        SetupSmsMfaResult retry = await laterHarness.Service.SetupSmsMfa(command, Ct);
        var verifyCommand = new VerifySmsMultiFactorAuthenticationCommand
        {
            WorkEmail = workEmail,
            Code = _harness.Cognito.ValidMfaCode,
            AuthenticationSession = retry.ShouldBeSuccess().AuthenticationSession,
        };
        (
            await laterHarness.Service.VerifySmsMultiFactorAuthentication(verifyCommand, Ct)
        ).ShouldBeSuccess();

        (await GetUserWithOrganisations(userIdentityId)).IsMfaResetPending.ShouldBeFalse();
        (await laterHarness.Service.SetupSmsMfa(command, Ct))
            .ShouldBeError()
            .ShouldBeOfType<SetupSmsMfaError.PhoneNumberAlreadyVerified>();
        (await laterHarness.Service.VerifySmsMultiFactorAuthentication(verifyCommand, Ct))
            .ShouldBeError()
            .ShouldBeOfType<VerifyMultiFactorAuthenticationError.AlreadyCompleted>();
    }

    [Fact]
    public async Task MarkMfaResetPending_ShouldClearPreviousSmsSetupAttempts()
    {
        var (setupToken, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        await _harness.GetClearedContext().MarkMfaResetPending(await GetUserId(userIdentityId), Ct);

        UserOnboardingRecord record = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(x => x.SetupToken == setupToken, Ct);
        record.SmsSetupAttemptCount.ShouldBe(0);
        record.LastSmsSetupAttemptAt.ShouldBeNull();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenRetriedBeforeSetupIsComplete_ReturnsAuthenticationSession()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        _harness.Cognito.SetPhoneNumber(userIdentityId, "+447400000001");
        _harness.Cognito.MarkPhoneNumberAsVerified(userIdentityId);

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenExistingPhoneNumberIsNotVerified_ReturnsAuthenticationSession()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        _harness.Cognito.SetPhoneNumber(userIdentityId, "+447400000001");

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenEmailCasingDiffers_ReturnsAuthenticationSession()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail.ToUpperInvariant(),
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        result.ShouldBeSuccess().AuthenticationSession.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenValid_ShouldEnableSmsWithoutChangingTheAuthenticatorAppOrPreference()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        AdminSetUserMFAPreferenceRequest request = GetMfaPreferenceRequests()
            .ShouldHaveSingleItem();
        request.SMSMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(true);
        request.SMSMfaSettings.PreferredMfa.ShouldBe(false);
        request.SoftwareTokenMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(false);
        request.SoftwareTokenMfaSettings.PreferredMfa.ShouldBe(false);
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenValidCode_ShouldRecordLastActiveForUserAndOrganisation()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult setupResult = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        VerifySmsMultiFactorAuthenticationResult result =
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = workEmail,
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = setupResult.ShouldBeSuccess().AuthenticationSession,
                },
                Ct
            );
        result.ShouldBeSuccess();

        await ShouldHaveRecordedSignIn(userIdentityId);
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenInvalidCode_ShouldNotRecordLastActive()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult setupResult = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );
        LastActiveSnapshot before = await GetLastActiveSnapshot(userIdentityId);

        await _harness.Service.VerifySmsMultiFactorAuthentication(
            new VerifySmsMultiFactorAuthenticationCommand
            {
                WorkEmail = workEmail,
                Code = "9999",
                AuthenticationSession = setupResult.ShouldBeSuccess().AuthenticationSession,
            },
            Ct
        );

        await ShouldNotHaveRecordedSignIn(userIdentityId, before);
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenInvalidCode_ReturnsInvalidCodeError()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult setupResult = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            TestContext.Current.CancellationToken
        );

        string session = setupResult.ShouldBeSuccess().AuthenticationSession;

        VerifySmsMultiFactorAuthenticationResult result =
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = workEmail,
                    Code = "9999",
                    AuthenticationSession = session,
                },
                TestContext.Current.CancellationToken
            );

        result.ShouldBeError().ShouldBeOfType<VerifyMultiFactorAuthenticationError.InvalidCode>();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenValidCode_ReturnsSuccess()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();

        SetupSmsMfaResult setupResult = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        VerifySmsMultiFactorAuthenticationResult result =
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = workEmail.ToUpperInvariant(),
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = setupResult.ShouldBeSuccess().AuthenticationSession,
                },
                Ct
            );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenSetupTokenWouldHaveExpired_ReturnsSuccess()
    {
        var (_, workEmail, _) = await CreateAndDoInitialUserSetup();
        var futureHarness = _harness.UpdateCurrentTime(_testTime + TimeSpan.FromDays(1));

        SetupSmsMfaResult setupResult = await futureHarness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );

        VerifySmsMultiFactorAuthenticationResult result =
            await futureHarness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = workEmail,
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = setupResult.ShouldBeSuccess().AuthenticationSession,
                },
                Ct
            );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenSessionIsRejected_ShouldNotChangeTheMfaPreference()
    {
        var (setupToken, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        await FinaliseUserSetup(setupToken);
        await _harness.GetClearedContext().MarkMfaResetPending(await GetUserId(userIdentityId), Ct);
        SetupSmsMfaResult setupResult = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );
        var command = new VerifySmsMultiFactorAuthenticationCommand
        {
            WorkEmail = workEmail,
            Code = _harness.Cognito.ValidMfaCode,
            AuthenticationSession = "made-up-session",
        };

        (await _harness.Service.VerifySmsMultiFactorAuthentication(command, Ct))
            .ShouldBeError()
            .ShouldBeOfType<VerifyMultiFactorAuthenticationError.SessionExpired>();

        GetMfaPreferenceRequests()
            .ShouldHaveSingleItem()
            .SMSMfaSettings.ShouldNotBeNull()
            .Enabled.ShouldBe(true);
        (
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                command with
                {
                    AuthenticationSession = setupResult.ShouldBeSuccess().AuthenticationSession,
                },
                Ct
            )
        ).ShouldBeSuccess();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenWorkEmailDoesNotExist_ReturnsSessionExpiredError()
    {
        await CreateAndDoInitialUserSetup();

        VerifySmsMultiFactorAuthenticationResult result =
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = "unknown.user@example.com",
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = "session",
                },
                Ct
            );

        result
            .ShouldBeError()
            .ShouldBeOfType<VerifyMultiFactorAuthenticationError.SessionExpired>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovedUser_ShouldNotBeAbleToContinueOnboarding(bool setupStarted)
    {
        UserOnboardingRecord originalRecord = await OnboardUserViaInviteWithTimeOffset(
            minutesInPast: 5
        );
        var resendResult = await _harness.Service.ResendSetupToken(
            new ResendSetupTokenCommand { SetupToken = originalRecord.SetupToken },
            TestContext.Current.CancellationToken
        );
        Guid correlationId = resendResult.ShouldBeSuccess();
        UserOnboardingRecord onboardingRecord = await _harness
            .GetClearedContext()
            .UserOnboardingRecords.AsNoTracking()
            .SingleAsync(
                x => x.CorrelationId == correlationId,
                TestContext.Current.CancellationToken
            );
        if (setupStarted)
        {
            await SetupUserWithTimeOffset(onboardingRecord.SetupToken, 0);
        }

        var userHarness = new ServiceTestHarness<IUserService>(_harness)
            .UpdateCurrentTime(_testTime)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = _creator.CognitoUsername,
                    UserRole = UserRole.Super,
                }
            );
        var removalResult = await userHarness.Service.RemoveUser(
            onboardingRecord.ResultingUserId,
            TestContext.Current.CancellationToken
        );
        removalResult.ShouldBeSuccess();
        _harness.Cognito.Mock.ClearReceivedCalls();
        _harness.Emails.Mock.ClearReceivedCalls();

        var validationResult = await _harness.Service.Validate(
            onboardingRecord.SetupToken,
            TestContext.Current.CancellationToken
        );
        validationResult.ShouldBeError().ShouldBeOfType<SetupTokenValidationError.DoesNotExist>();

        var setupAttempt = await _harness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = onboardingRecord.SetupToken,
            },
            TestContext.Current.CancellationToken
        );
        setupAttempt.ShouldBeError().ShouldBeOfType<UserSetupError.DoesNotExist>();

        foreach (
            ResendSetupTokenCommand command in new[]
            {
                new ResendSetupTokenCommand { SetupToken = onboardingRecord.SetupToken },
                new ResendSetupTokenCommand { CorrelationId = correlationId },
            }
        )
        {
            var resendAttempt = await _harness.Service.ResendSetupToken(
                command,
                TestContext.Current.CancellationToken
            );
            resendAttempt.ShouldBeError().ShouldBeOfType<ResendSetupTokenError.DoesNotExist>();
        }

        _harness.Cognito.Mock.ReceivedCalls().ShouldBeEmpty();
        _harness.Emails.Mock.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_ShouldCallAssociateSoftwareTokenAsync()
    {
        var exampleAccessToken = "access_token";
        _ = await _harness.Service.InitiateUpdateMultiFactorAuthentication(
            exampleAccessToken,
            StepUpToken,
            Ct
        );

        await _harness
            .Cognito.Mock.Received(1)
            .AssociateSoftwareTokenAsync(
                Arg.Is<AssociateSoftwareTokenRequest>(r => r.AccessToken == exampleAccessToken),
                Ct
            );
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("rejected-token")]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenStepUpTokenRejected_ShouldNotCallCognito(
        string? stepUpToken
    )
    {
        var result = await _harness.Service.InitiateUpdateMultiFactorAuthentication(
            "access_token",
            stepUpToken,
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<InitiateMultiFactorAuthenticationUpdateError.ReauthenticationRequired>();
        _harness.Cognito.Mock.ReceivedCalls().ShouldBeEmpty();
    }

    public static TheoryData<AmazonServiceException> ThrottlingExceptions =>
        new()
        {
            new TooManyRequestsException("throttled") { StatusCode = HttpStatusCode.BadRequest },
            new LimitExceededException("limit") { StatusCode = HttpStatusCode.BadRequest },
        };

    [Theory]
    [MemberData(nameof(ThrottlingExceptions))]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenCognitoThrottles_ShouldRestoreTheStepUpTokenAndReturnSetupRejected(
        AmazonServiceException exception
    )
    {
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .ThrowsAsync(exception);

        var result = await _harness.Service.InitiateUpdateMultiFactorAuthentication(
            "access_token",
            StepUpToken,
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<InitiateMultiFactorAuthenticationUpdateError.SetupRejected>();
        await ShouldHaveRestoredStepUpToken();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenCognitoThrottlesAndRestoreIsSkipped_ShouldReturnReauthenticationRequired()
    {
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .ThrowsAsync(
                new TooManyRequestsException("throttled") { StatusCode = HttpStatusCode.BadRequest }
            );
        _reauthenticationService.RestoreStepUpToken(_consumedStepUpToken).Returns(false);

        var result = await _harness.Service.InitiateUpdateMultiFactorAuthentication(
            "access_token",
            StepUpToken,
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<InitiateMultiFactorAuthenticationUpdateError.ReauthenticationRequired>();
        await ShouldHaveRestoredStepUpToken();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenCognitoRejectsPermanently_ShouldKeepTheStepUpTokenUsed()
    {
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .ThrowsAsync(
                new NotAuthorizedException("revoked") { StatusCode = HttpStatusCode.BadRequest }
            );

        await Should.ThrowAsync<NotAuthorizedException>(() =>
            _harness.Service.InitiateUpdateMultiFactorAuthentication(
                "access_token",
                StepUpToken,
                Ct
            )
        );

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenCognitoErrors_ShouldKeepTheStepUpTokenUsed()
    {
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .ThrowsAsync(
                new InternalErrorException("unavailable")
                {
                    StatusCode = HttpStatusCode.InternalServerError,
                }
            );

        await Should.ThrowAsync<InternalErrorException>(() =>
            _harness.Service.InitiateUpdateMultiFactorAuthentication(
                "access_token",
                StepUpToken,
                Ct
            )
        );

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_WhenConnectionFails_ShouldKeepTheStepUpTokenUsed()
    {
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .ThrowsAsync(new HttpRequestException("connection reset"));

        await Should.ThrowAsync<HttpRequestException>(() =>
            _harness.Service.InitiateUpdateMultiFactorAuthentication(
                "access_token",
                StepUpToken,
                Ct
            )
        );

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task InitiateUpdateMultiFactorAuthentication_ShouldReturnSecretInTheOtp()
    {
        var secret = "verysecretsecretcode";
        _harness
            .Cognito.Mock.AssociateSoftwareTokenAsync(Arg.Any<AssociateSoftwareTokenRequest>(), Ct)
            .Returns(new AssociateSoftwareTokenResponse() { SecretCode = secret });

        var exampleAccessToken = "access_token";
        var result = await _harness.Service.InitiateUpdateMultiFactorAuthentication(
            exampleAccessToken,
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess().OtpAuthUri.AbsoluteUri.ShouldContain($"secret={secret}");
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WithValidCode_ReturnsSuccess()
    {
        var accessToken = "access_token";
        var code = "123456";
        int emailsSentSoFar = _harness.Emails.SentCommands.Count;

        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );

        var result = await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            accessToken,
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = code },
            Ct
        );

        result.ShouldBeSuccess();

        await _harness
            .Cognito.Mock.Received(1)
            .VerifySoftwareTokenAsync(
                Arg.Is<VerifySoftwareTokenRequest>(r =>
                    r.AccessToken == accessToken && r.UserCode == code
                ),
                Ct
            );

        _harness.Emails.SentCommands.Count.ShouldBe(emailsSentSoFar + 1);
        SendEmailCommand sent = _harness.Emails.SentCommands.Last();
        sent.RecipientAddress.ShouldBe(_currentUser);
        sent.PersonIdentifier.ShouldBe(_creator.CognitoUsername);
        sent.Email.ShouldBeOfType<SecurityNotificationEmail>()
            .ChangedValue.ShouldBe(ChangedUserData.AuthenticatorApp);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WithValidCode_ShouldEnableTheAuthenticatorAppWithoutChangingSmsOrPreference()
    {
        AddCreatorToCognito(mfaSetup: false);
        _harness.Cognito.SetPhoneNumber(_creator.CognitoUsername, "+447700900123");
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );

        await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        AdminSetUserMFAPreferenceRequest request = GetMfaPreferenceRequests()
            .ShouldHaveSingleItem();
        request.SoftwareTokenMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(true);
        request.SoftwareTokenMfaSettings.PreferredMfa.ShouldBe(false);
        request.SMSMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(true);
        request.SMSMfaSettings.PreferredMfa.ShouldBe(false);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WithInvalidCode_ReturnsInvalidCodeError()
    {
        var accessToken = "access_token";
        var code = "123456";
        int emailsSentSoFar = _harness.Emails.SentCommands.Count;

        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.ERROR }
            );

        var result = await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            accessToken,
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = code },
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<VerifyMultiFactorAuthenticationUpdateError.InvalidCode>();

        _harness.Emails.SentCommands.Count.ShouldBe(emailsSentSoFar);
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_ShouldCallAdminUpdateUserAttributesForCurrentUser()
    {
        const string phoneNumber = "+447123123123";

        var result = await _harness.Service.InitiateUpdateSmsMultiFactorAuthentication(
            "access_token",
            phoneNumber,
            StepUpToken,
            Ct
        );

        result.IsOk.ShouldBeTrue();
        await _harness
            .Cognito.Mock.Received(1)
            .AdminUpdateUserAttributesAsync(
                Arg.Is<AdminUpdateUserAttributesRequest>(r =>
                    r.Username == _creator.CognitoUsername.Value
                    && r.UserAttributes.Count == 1
                    && r.UserAttributes.Any(a => a.Name == "phone_number" && a.Value == phoneNumber)
                ),
                Ct
            );
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("rejected-token")]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenStepUpTokenRejected_ShouldNotCallCognito(
        string? stepUpToken
    )
    {
        var result = await _harness.Service.InitiateUpdateSmsMultiFactorAuthentication(
            "access_token",
            "+447123123123",
            stepUpToken,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<InitiateSmsMfaUpdateError.ReauthenticationRequired>();
        _harness.Cognito.Mock.ReceivedCalls().ShouldBeEmpty();
    }

    public static TheoryData<AmazonServiceException> SmsThrottledExceptions =>
        new()
        {
            new TooManyRequestsException("throttled") { StatusCode = HttpStatusCode.BadRequest },
            new LimitExceededException("limit") { StatusCode = HttpStatusCode.BadRequest },
        };

    [Theory]
    [MemberData(nameof(SmsThrottledExceptions))]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenThrottled_ShouldRestoreTheStepUpToken(
        AmazonServiceException exception
    )
    {
        MockAdminUpdateUserAttributesThrows(exception);

        var result = await InitiateUpdateSmsMultiFactorAuthentication();

        result.ShouldBeError().ShouldBeOfType<InitiateSmsMfaUpdateError.TooManyRequests>();
        await ShouldHaveRestoredStepUpToken();
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenThrottledAndRestoreIsSkipped_ShouldReturnReauthenticationRequired()
    {
        _reauthenticationService.RestoreStepUpToken(_consumedStepUpToken).Returns(false);
        MockAdminUpdateUserAttributesThrows(
            new TooManyRequestsException("throttled") { StatusCode = HttpStatusCode.BadRequest }
        );

        var result = await InitiateUpdateSmsMultiFactorAuthentication();

        result.ShouldBeError().ShouldBeOfType<InitiateSmsMfaUpdateError.ReauthenticationRequired>();
    }

    public static TheoryData<AmazonServiceException> SmsRejectedExceptions =>
        new()
        {
            new CodeDeliveryFailureException("failed") { StatusCode = HttpStatusCode.BadRequest },
            new InvalidParameterException("invalid") { StatusCode = HttpStatusCode.BadRequest },
        };

    [Theory]
    [MemberData(nameof(SmsRejectedExceptions))]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenRejected_ShouldUseUpTheStepUpToken(
        AmazonServiceException exception
    )
    {
        MockAdminUpdateUserAttributesThrows(exception);

        var result = await InitiateUpdateSmsMultiFactorAuthentication();

        result.ShouldBeError().ShouldBeOfType<InitiateSmsMfaUpdateError.CodeDeliveryFailed>();
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenCognitoServerError_ShouldUseUpTheStepUpToken()
    {
        MockAdminUpdateUserAttributesThrows(
            new InternalErrorException("error") { StatusCode = HttpStatusCode.InternalServerError }
        );

        await Should.ThrowAsync<InternalErrorException>(InitiateUpdateSmsMultiFactorAuthentication);

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    private void MockAdminUpdateUserAttributesThrows(Exception exception) =>
        _harness
            .Cognito.Mock.AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Ct
            )
            .ThrowsAsync(exception);

    private Task<InitiateSmsMfaUpdateResult> InitiateUpdateSmsMultiFactorAuthentication() =>
        _harness.Service.InitiateUpdateSmsMultiFactorAuthentication(
            "access_token",
            "+447123123123",
            StepUpToken,
            Ct
        );

    [Fact]
    public async Task InitiateUpdateSmsMultiFactorAuthentication_WhenConnectionFails_ShouldUseUpTheStepUpToken()
    {
        _harness
            .Cognito.Mock.AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Ct
            )
            .ThrowsAsync(new HttpRequestException("connection reset"));

        await Should.ThrowAsync<HttpRequestException>(() =>
            _harness.Service.InitiateUpdateSmsMultiFactorAuthentication(
                "access_token",
                "+447123123123",
                StepUpToken,
                Ct
            )
        );

        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenValidCode_ShouldCallVerifyUserAttributeAsyncAndSendSecurityNotification()
    {
        const string accessToken = "access_token";
        string code = _harness.Cognito.ValidMfaCode;
        int emailsSentSoFar = _harness.Emails.SentCommands.Count;

        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(accessToken, code, Ct);

        await _harness
            .Cognito.Mock.Received(1)
            .VerifyUserAttributeAsync(
                Arg.Is<VerifyUserAttributeRequest>(r =>
                    r.AccessToken == accessToken
                    && r.AttributeName == "phone_number"
                    && r.Code == code
                ),
                Ct
            );

        _harness.Emails.SentCommands.Count.ShouldBe(emailsSentSoFar + 1);
        SendEmailCommand sent = _harness.Emails.SentCommands.Last();
        sent.RecipientAddress.ShouldBe(_currentUser);
        sent.PersonIdentifier.ShouldBe(_creator.CognitoUsername);
        sent.Email.ShouldBeOfType<SecurityNotificationEmail>()
            .ChangedValue.ShouldBe(ChangedUserData.PhoneNumber);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenValidCode_ShouldEnableSmsWithoutChangingTheAuthenticatorAppOrPreference()
    {
        AddCreatorToCognito(mfaSetup: true);
        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            _harness.Cognito.ValidMfaCode,
            Ct
        );

        AdminSetUserMFAPreferenceRequest request = GetMfaPreferenceRequests()
            .ShouldHaveSingleItem();
        request.SMSMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(true);
        request.SMSMfaSettings.PreferredMfa.ShouldBe(false);
        request.SoftwareTokenMfaSettings.ShouldNotBeNull().Enabled.ShouldBe(true);
        request.SoftwareTokenMfaSettings.PreferredMfa.ShouldBe(false);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenInvalidCode_ShouldNotSendEmail()
    {
        int emailsSentSoFar = _harness.Emails.SentCommands.Count;

        var result = await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            "1234",
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<VerifySmsMfaUpdateError.InvalidCode>();
        _harness.Emails.SentCommands.Count.ShouldBe(emailsSentSoFar);
    }

    public static TheoryData<Exception, Type> VerifySmsRejections =>
        new()
        {
            { new ExpiredCodeException("expired"), typeof(VerifySmsMfaUpdateError.InvalidCode) },
            {
                new LimitExceededException("limit"),
                typeof(VerifySmsMfaUpdateError.TooManyRequests)
            },
            {
                new TooManyRequestsException("throttled"),
                typeof(VerifySmsMfaUpdateError.TooManyRequests)
            },
            {
                new TooManyFailedAttemptsException("attempts"),
                typeof(VerifySmsMfaUpdateError.TooManyRequests)
            },
            {
                new InvalidParameterException("no pending update"),
                typeof(VerifySmsMfaUpdateError.InvalidCode)
            },
            { new AliasExistsException("alias"), typeof(VerifySmsMfaUpdateError.InvalidCode) },
            { new NotAuthorizedException("revoked"), typeof(VerifySmsMfaUpdateError.InvalidCode) },
        };

    [Theory]
    [MemberData(nameof(VerifySmsRejections))]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenCognitoRejects_ShouldMapError(
        Exception exception,
        Type expectedError
    )
    {
        _harness
            .Cognito.Mock.VerifyUserAttributeAsync(Arg.Any<VerifyUserAttributeRequest>(), Ct)
            .ThrowsAsync(exception);

        var result = await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            _harness.Cognito.ValidMfaCode,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType(expectedError);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenCognitoServerError_ShouldThrow()
    {
        _harness
            .Cognito.Mock.VerifyUserAttributeAsync(Arg.Any<VerifyUserAttributeRequest>(), Ct)
            .ThrowsAsync(
                new InternalErrorException("error")
                {
                    StatusCode = HttpStatusCode.InternalServerError,
                }
            );

        await Should.ThrowAsync<InternalErrorException>(() =>
            _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
                "access_token",
                _harness.Cognito.ValidMfaCode,
                Ct
            )
        );
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenNonCognitoError_ShouldThrow()
    {
        _harness
            .Cognito.Mock.VerifyUserAttributeAsync(Arg.Any<VerifyUserAttributeRequest>(), Ct)
            .ThrowsAsync(new AmazonClientException("network"));

        await Should.ThrowAsync<AmazonClientException>(() =>
            _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
                "access_token",
                _harness.Cognito.ValidMfaCode,
                Ct
            )
        );
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WithValidCode_ShouldAddMfaUpdatedAudit()
    {
        AddCreatorToCognito(mfaSetup: true);
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );

        await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        await ShouldHaveSingleMfaUpdatedAudit(_creator.Id, MfaMethod.AuthenticatorApp);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WhenPreferenceUpdateFails_ShouldStillAddMfaUpdatedAudit()
    {
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );

        var result = await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        result.IsOk.ShouldBeTrue();
        await ShouldHaveSingleMfaUpdatedAudit(_creator.Id, MfaMethod.AuthenticatorApp);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenPreferenceUpdateFails_ShouldNotAddMfaUpdatedAudit()
    {
        // Phone number not marked as verified, so Cognito rejects enabling SMS MFA.
        AddCreatorToCognito(mfaSetup: true);

        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            _harness.Cognito.ValidMfaCode,
            Ct
        );

        GetMfaPreferenceRequests().ShouldHaveSingleItem();
        await ShouldHaveNoMfaUpdatedAudits();
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WhenRequestContextHasPendingChanges_ShouldSaveOnlyAudit()
    {
        AddCreatorToCognito(mfaSetup: true);
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );
        IIdentityAdministrationService service = _harness.Service;
        User tracked = await Context
            .Users.Include(x => x.UserOrgMemberships)
            .SingleAsync(x => x.Id == _creator.Id, Ct);
        DateTime? originalLastActive = tracked.LastActive;
        tracked.RecordSignIn(_testTime.AddDays(1));

        await service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        await ShouldHaveSingleMfaUpdatedAudit(_creator.Id, MfaMethod.AuthenticatorApp);
        (
            await _harness
                .GetClearedContext()
                .Users.Where(x => x.Id == _creator.Id)
                .Select(x => x.LastActive)
                .SingleAsync(Ct)
        ).ShouldBe(originalLastActive);
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WithInvalidCode_ShouldNotAddMfaUpdatedAudit()
    {
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.ERROR }
            );

        await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        await ShouldHaveNoMfaUpdatedAudits();
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenValidCode_ShouldAddMfaUpdatedAudit()
    {
        AddCreatorToCognito(mfaSetup: true);
        _harness.Cognito.MarkPhoneNumberAsVerified(_creator.CognitoUsername);
        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            _harness.Cognito.ValidMfaCode,
            Ct
        );

        await ShouldHaveSingleMfaUpdatedAudit(_creator.Id, MfaMethod.Sms);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenInvalidCode_ShouldNotAddMfaUpdatedAudit()
    {
        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication("access_token", "1234", Ct);

        await ShouldHaveNoMfaUpdatedAudits();
    }

    private async Task ShouldHaveSingleMfaUpdatedAudit(int userId, MfaMethod method)
    {
        UserAudit audit = (
            await _harness
                .GetClearedContext()
                .UserAudits.Where(x => x.EventType == IamEventType.MfaUpdated)
                .ToListAsync(Ct)
        ).ShouldHaveSingleItem();

        audit.UserId.ShouldBe(userId);
        audit.UpdatedBy.ShouldBe(userId);
        audit.UpdatedAt.ShouldBe(_testTime);
        audit.NewValue.ShouldBe(method.ToString());
        audit.OldValue.ShouldBeNull();
        audit.FieldPath.ShouldBeNull();
    }

    private async Task ShouldHaveNoMfaUpdatedAudits()
    {
        (
            await _harness
                .GetClearedContext()
                .UserAudits.AnyAsync(x => x.EventType == IamEventType.MfaUpdated, Ct)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_WhenEmailFails_ShouldStillReturnSuccessAndLogError()
    {
        ArrangeSoftwareTokenVerificationSucceeds();
        ArrangeEmailSendingFails();

        var result = await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        result.ShouldBeSuccess();
        ShouldHaveLoggedSecurityNotificationFailure();
    }

    [Fact]
    public async Task VerifyMultiFactorAuthenticationUpdate_ShouldSendEmailWithoutRequestCancellation()
    {
        ArrangeSoftwareTokenVerificationSucceeds();

        await _harness.Service.VerifyMultiFactorAuthenticationUpdate(
            "access_token",
            new VerifyMultiFactorAuthenticationUpdateCommand() { Code = "123456" },
            Ct
        );

        await _harness
            .Emails.Mock.Received(1)
            .SendEmail(Arg.Any<SendEmailCommand>(), CancellationToken.None);
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_WhenEmailFails_ShouldNotThrowAndLogError()
    {
        ArrangeEmailSendingFails();

        await Should.NotThrowAsync(async () =>
            await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
                "access_token",
                _harness.Cognito.ValidMfaCode,
                Ct
            )
        );

        ShouldHaveLoggedSecurityNotificationFailure();
    }

    [Fact]
    public async Task VerifyUpdateSmsMultiFactorAuthentication_ShouldSendEmailWithoutRequestCancellation()
    {
        await _harness.Service.VerifyUpdateSmsMultiFactorAuthentication(
            "access_token",
            _harness.Cognito.ValidMfaCode,
            Ct
        );

        await _harness
            .Emails.Mock.Received(1)
            .SendEmail(Arg.Any<SendEmailCommand>(), CancellationToken.None);
    }

    private void ArrangeSoftwareTokenVerificationSucceeds() =>
        _harness
            .Cognito.Mock.VerifySoftwareTokenAsync(
                Arg.Any<VerifySoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new VerifySoftwareTokenResponse { Status = VerifySoftwareTokenResponseType.SUCCESS }
            );

    private void ArrangeEmailSendingFails() =>
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Email service unavailable"));

    private void ShouldHaveLoggedSecurityNotificationFailure() =>
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == Microsoft.Extensions.Logging.LogLevel.Error
            && string.Equals(
                e.CategoryName,
                typeof(IdentityAdministrationService).FullName,
                StringComparison.Ordinal
            )
            && e.Exception is InvalidOperationException
        );

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordCorrect_ShouldCallCognitoAndSendSecurityNotification()
    {
        const string accessToken = "access_token";
        const string newPassword = "9U26=e6p9g[R";
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            accessToken,
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = newPassword,
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess();
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
        await _harness
            .Cognito.Mock.Received(1)
            .ChangePasswordAsync(
                Arg.Is<ChangePasswordRequest>(r =>
                    r.AccessToken == accessToken
                    && r.PreviousPassword == TestUserPassword
                    && r.ProposedPassword == newPassword
                ),
                Ct
            );
        _harness.Emails.SentCommands.Count.ShouldBe(emailsSentSoFar + 1);
        SendEmailCommand sent = _harness.Emails.SentCommands.Last();
        sent.RecipientAddress.ShouldBe(_currentUser);
        sent.PersonIdentifier.ShouldBe(_creator.CognitoUsername);
        sent.Email.ShouldBeOfType<SecurityNotificationEmail>()
            .ChangedValue.ShouldBe(ChangedUserData.Password);
    }

    [Fact]
    public async Task ChangePassword_WhenSuccessful_ShouldSignOutEverywhereAndRevokeIssuedTokens()
    {
        const string accessToken = "access_token";
        DateTime changedAt = _testTime.AddMilliseconds(750);
        var harness = _harness.UpdateCurrentTime(changedAt);

        ChangePasswordResult result = await harness.Service.ChangePassword(
            accessToken,
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess();
        await harness
            .Cognito.Mock.Received(1)
            .GlobalSignOutAsync(
                Arg.Is<GlobalSignOutRequest>(r => r.AccessToken == accessToken),
                Arg.Any<CancellationToken>()
            );
        User user = await harness
            .GetClearedContext()
            .Users.SingleAsync(x => x.Id == _creator.Id, Ct);
        // Truncated to whole seconds to match the precision of a JWT's iat claim.
        user.TokensValidAfter.ShouldBe(_testTime);
    }

    [Fact]
    public async Task ChangePassword_WhenSuccessful_ShouldDeleteTheStepUpToken()
    {
        await Context.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO ukps.user_step_up_token (user_id, token_hash, expires_at, issued_at) VALUES ({_creator.Id}, 'hash', {_testTime.AddMinutes(5)}, {_testTime})",
            Ct
        );

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess();
        (
            await _harness
                .GetClearedContext()
                .UserStepUpTokens.AnyAsync(x => x.UserId == _creator.Id, Ct)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task ChangePassword_WhenGlobalSignOutFails_ShouldStillSucceedAndRevokeIssuedTokens()
    {
        _harness
            .Cognito.Mock.GlobalSignOutAsync(
                Arg.Any<GlobalSignOutRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TooManyRequestsException("throttled"));
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess();
        User user = await _harness
            .GetClearedContext()
            .Users.SingleAsync(x => x.Id == _creator.Id, Ct);
        user.TokensValidAfter.ShouldNotBeNull();
        user.PasswordChangedAt.ShouldBe(_testTime);
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar + 1);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordIncorrect_ShouldReturnIncorrectCurrentPasswordAndNotSendEmail()
    {
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = "wrong-password",
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ChangePasswordError.IncorrectCurrentPassword>();
        await ShouldHaveRestoredStepUpToken();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar);
        await _harness
            .Cognito.Mock.DidNotReceive()
            .GlobalSignOutAsync(Arg.Any<GlobalSignOutRequest>(), Arg.Any<CancellationToken>());
        User user = await _harness
            .GetClearedContext()
            .Users.SingleAsync(x => x.Id == _creator.Id, Ct);
        user.TokensValidAfter.ShouldBeNull();
    }

    [Fact]
    public async Task ChangePassword_WhenNewPasswordInvalid_ShouldReturnInvalidPasswordAndNotSendEmail()
    {
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = _harness.Cognito.InvalidPassword,
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ChangePasswordError.InvalidPassword>();
        await ShouldHaveRestoredStepUpToken();
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar);
    }

    public static TheoryData<Exception, Type> ChangePasswordCognitoErrors =>
        new()
        {
            { new InvalidParameterException("bad"), typeof(ChangePasswordError.InvalidPassword) },
            {
                new PasswordHistoryPolicyViolationException("reused"),
                typeof(ChangePasswordError.HistoryPolicyViolation)
            },
            { new LimitExceededException("limit"), typeof(ChangePasswordError.TooManyRequests) },
            {
                new TooManyRequestsException("throttled"),
                typeof(ChangePasswordError.TooManyRequests)
            },
        };

    [Theory]
    [MemberData(nameof(ChangePasswordCognitoErrors))]
    public async Task ChangePassword_WhenCognitoThrows_ShouldMapToError(
        Exception exception,
        Type expectedError
    )
    {
        _harness
            .Cognito.Mock.ChangePasswordAsync(
                Arg.Any<ChangePasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(exception);
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType(expectedError);
        if (expectedError == typeof(ChangePasswordError.TooManyRequests))
        {
            await ShouldHaveConsumedStepUpTokenWithoutRestoring();
        }
        else
        {
            await ShouldHaveRestoredStepUpToken();
        }
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("rejected-token")]
    public async Task ChangePassword_WhenStepUpTokenRejected_ShouldReturnReauthenticationRequiredAndChangeNothing(
        string? stepUpToken
    )
    {
        int emailsSentSoFar = _harness.Emails.Sent.Count;

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            stepUpToken,
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<ChangePasswordError.ReauthenticationRequired>();
        await _harness
            .Cognito.Mock.DidNotReceive()
            .ChangePasswordAsync(Arg.Any<ChangePasswordRequest>(), Arg.Any<CancellationToken>());
        await _harness
            .Cognito.Mock.DidNotReceive()
            .GlobalSignOutAsync(Arg.Any<GlobalSignOutRequest>(), Arg.Any<CancellationToken>());
        _harness.Emails.Sent.Count.ShouldBe(emailsSentSoFar);
        User user = await _harness
            .GetClearedContext()
            .Users.SingleAsync(x => x.Id == _creator.Id, Ct);
        user.TokensValidAfter.ShouldBeNull();
    }

    [Fact]
    public async Task ChangePassword_WhenOutcomeUnknown_ShouldThrowAndKeepTheStepUpTokenUsed()
    {
        _harness
            .Cognito.Mock.ChangePasswordAsync(
                Arg.Any<ChangePasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InternalErrorException("unavailable"));

        Func<Task<ChangePasswordResult>> act = () =>
            _harness.Service.ChangePassword(
                "access_token",
                new ChangePasswordCommand
                {
                    CurrentPassword = TestUserPassword,
                    NewPassword = "9U26=e6p9g[R",
                },
                StepUpToken,
                Ct
            );

        await act.ShouldThrowAsync<InternalErrorException>();
        await ShouldHaveConsumedStepUpTokenWithoutRestoring();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenValid_ShouldTrackThePasswordCheckForTheReturnedSession()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();

        string authenticationSession = await SetupSmsMfaAndGetSession(workEmail);

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(await GetUserId(userIdentityId))
        ).ShouldNotBeNull();
        session.SessionHash.ShouldBe(PasswordSignInAttempt.Hash(authenticationSession));
        session.PasswordCheckPassedAt.ShouldBe(_testTime);
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task SetupSmsMfa_WhenPasswordIsIncorrect_ShouldNotTrackAPasswordCheck()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();

        await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(await GetUserId(userIdentityId))).ShouldBeNull();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenValidCode_ShouldTrackMfaCompleted()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        string authenticationSession = await SetupSmsMfaAndGetSession(workEmail);

        VerifySmsMultiFactorAuthenticationResult result =
            await _harness.Service.VerifySmsMultiFactorAuthentication(
                new VerifySmsMultiFactorAuthenticationCommand
                {
                    WorkEmail = workEmail,
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = authenticationSession,
                },
                Ct
            );

        result.ShouldBeSuccess();
        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(await GetUserId(userIdentityId))
        ).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBe(_testTime);
        session.CompletedSignInAfter(null).ShouldBeTrue();
    }

    [Fact]
    public async Task VerifySmsMultiFactorAuthentication_WhenInvalidCode_ShouldNotTrackMfaCompleted()
    {
        var (_, workEmail, userIdentityId) = await CreateAndDoInitialUserSetup();
        string authenticationSession = await SetupSmsMfaAndGetSession(workEmail);

        await _harness.Service.VerifySmsMultiFactorAuthentication(
            new VerifySmsMultiFactorAuthenticationCommand
            {
                WorkEmail = workEmail,
                Code = "9999",
                AuthenticationSession = authenticationSession,
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(await GetUserId(userIdentityId)))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task ChangePassword_WhenSuccessful_ShouldDeleteThePasswordSignInAttempts()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _creator.Id,
            "session",
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(_creator.Id, "session");

        ChangePasswordResult result = await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = TestUserPassword,
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        result.ShouldBeSuccess();
        (await _harness.GetPasswordSignInAttempts(_creator.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordIncorrect_ShouldKeepThePasswordSignInAttempt()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _creator.Id,
            "session",
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(_creator.Id, "session");

        await _harness.Service.ChangePassword(
            "access_token",
            new ChangePasswordCommand
            {
                CurrentPassword = "wrong-password",
                NewPassword = "9U26=e6p9g[R",
            },
            StepUpToken,
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(_creator.Id))
            .ShouldNotBeNull()
            .CompletedSignInAfter(null)
            .ShouldBeTrue();
    }

    private async Task<string> SetupSmsMfaAndGetSession(string workEmail)
    {
        SetupSmsMfaResult result = await _harness.Service.SetupSmsMfa(
            new SetupSmsMfaCommand
            {
                WorkEmail = workEmail,
                PhoneNumber = "07400123456",
                Password = _validSetupUserCommand.NewPassword,
            },
            Ct
        );
        return result.ShouldBeSuccess().AuthenticationSession;
    }

    private Task<int> GetUserId(CognitoUsername userIdentityId) =>
        _harness
            .GetClearedContext()
            .Users.Where(x => x.CognitoUsername == userIdentityId)
            .Select(x => x.Id)
            .SingleAsync(Ct);

    private async Task ShouldHaveConsumedStepUpTokenWithoutRestoring()
    {
        await _reauthenticationService
            .Received(1)
            .TryConsumeStepUpToken(StepUpToken, Arg.Any<CancellationToken>());
        await _reauthenticationService
            .DidNotReceive()
            .RestoreStepUpToken(Arg.Any<ConsumedStepUpToken>());
    }

    private async Task ShouldHaveRestoredStepUpToken() =>
        await _reauthenticationService.Received(1).RestoreStepUpToken(_consumedStepUpToken);

    private async Task<(
        Guid SetupToken,
        string WorkEmail,
        CognitoUsername userIdentityId
    )> CreateAndDoInitialUserSetup()
    {
        UserOnboardingRecord onboardingRecord = await OnboardUserViaInviteWithTimeOffset(
            minutesInPast: 15
        );
        await SetupUserWithTimeOffset(onboardingRecord.SetupToken, minutesInPast: 1);
        return (
            onboardingRecord.SetupToken,
            onboardingRecord.ResultingUser!.WorkEmail,
            onboardingRecord.ResultingUser.CognitoUsername
        );
    }

    private async Task FinaliseUserSetup(Guid setupToken)
    {
        AppDbContext context = _harness.GetClearedContext();
        UserOnboardingRecord record = await context
            .UserOnboardingRecords.Include(x => x.ResultingUser)
                .ThenInclude(x => x!.UserOrgMemberships)
            .SingleAsync(x => x.SetupToken == setupToken, Ct);
        record.ResultingUser!.FinaliseSetup(_testTime);
        await context.SaveChangesAsync(Ct);
    }

    private async Task ShouldHaveRecordedSignIn(CognitoUsername userIdentityId)
    {
        User user = await GetUserWithOrganisations(userIdentityId);
        user.LastActive.ShouldBe(_testTime);
        user.UserOrgMemberships.ShouldNotBeEmpty();
        user.UserOrgMemberships.ShouldAllBe(x => x.Organisation!.LastActive == _testTime);
    }

    private async Task ShouldNotHaveRecordedSignIn(
        CognitoUsername userIdentityId,
        LastActiveSnapshot before
    )
    {
        LastActiveSnapshot after = await GetLastActiveSnapshot(userIdentityId);
        after.User.ShouldBe(before.User);
        after.Organisations.ShouldNotBeEmpty();
        after.Organisations.ShouldBe(before.Organisations);
    }

    private async Task<LastActiveSnapshot> GetLastActiveSnapshot(CognitoUsername userIdentityId)
    {
        User user = await GetUserWithOrganisations(userIdentityId);
        return new LastActiveSnapshot(
            user.LastActive,
            user.UserOrgMemberships!.ToDictionary(
                x => x.OrganisationId,
                x => x.Organisation!.LastActive
            )
        );
    }

    private async Task<User> GetUserWithOrganisations(CognitoUsername userIdentityId)
    {
        return await _harness
            .GetClearedContext()
            .Users.Include(x => x.UserOrgMemberships)!
                .ThenInclude(x => x.Organisation)
            .SingleAsync(x => x.CognitoUsername == userIdentityId, Ct);
    }

    private async Task<UserOnboardingRecord> OnboardUserViaSelfSignUpFlow()
    {
        var registrationHarness = new ServiceTestHarness<IUserRegistrationService>(_harness)
            .UpdateCurrentUser(x => x with { CognitoUsername = _creator.CognitoUsername })
            .UpdateCurrentTime(_testTime);

        var organisationFaker = new OrganisationFaker().RuleFor(
            x => x.Status,
            _ => UserOrgStatus.Active
        );
        Organisation organisation = await AddEntity(
            organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        var registrationRequest = new RegisterUserCommandDto()
        {
            FullName = "Test",
            WorkEmail = "example@email.com",
            PhoneNumber = new TelephoneNumberFaker().Generate(),
        };
        var registrationResult = await registrationHarness.Service.RegisterUser(
            organisation.Id,
            registrationRequest,
            TestContext.Current.CancellationToken
        );
        registrationResult.ShouldBeSuccess();
        var request = await registrationHarness
            .GetClearedContext()
            .UserRegistrationRequests.FirstAsync(
                x => x.WorkEmail == registrationRequest.WorkEmail,
                TestContext.Current.CancellationToken
            );

        var approveResult = await registrationHarness.Service.ApproveRequest(
            organisation.Id,
            request.Id,
            TestContext.Current.CancellationToken
        );
        approveResult.ShouldBeSuccess();

        var user =
            await registrationHarness
                .GetClearedContext()
                .Users.Include(x => x.OnboardingRecord)
                .FirstOrDefaultAsync(
                    x => x.WorkEmail == request.WorkEmail,
                    TestContext.Current.CancellationToken
                )
            ?? throw new InvalidOperationException("Could not find expected user.");

        return user.OnboardingRecord!;
    }

    private async Task<UserOnboardingRecord> OnboardUserViaInviteWithTimeOffset(int minutesInPast)
    {
        var organisationFaker = new OrganisationFaker();
        Organisation organisation = await AddEntity(
            organisationFaker.Generate(),
            TestContext.Current.CancellationToken
        );

        DateTime createdAtTime = _testTime - TimeSpan.FromMinutes(minutesInPast);
        var userAdminHarness = new ServiceTestHarness<IUserAdministrationService>(_harness)
            .UpdateCurrentUser(x => x with { CognitoUsername = _creator.CognitoUsername })
            .UpdateCurrentTime(createdAtTime);
        OnboardUserCommandDtoFaker onboardUserCommandDtoFaker = new OnboardUserCommandDtoFaker();
        Result<int, OnboardUserError> result = await userAdminHarness.Service.OnboardUser(
            onboardUserCommandDtoFaker.Generate() with
            {
                OrganisationId = organisation.Id,
            },
            TestContext.Current.CancellationToken
        );
        var userId = result.ShouldBeSuccess();

        var user =
            await userAdminHarness
                .GetClearedContext()
                .Users.Include(x => x.OnboardingRecord)
                .FirstOrDefaultAsync(x => x.Id == userId, TestContext.Current.CancellationToken)
            ?? throw new InvalidOperationException("Could not find expected user.");

        return user.OnboardingRecord!;
    }

    private async Task SetupUserWithTimeOffset(Guid setupToken, int minutesInPast)
    {
        DateTime consumedAtTime = _testTime - TimeSpan.FromMinutes(minutesInPast);
        var setupUserHarness = ConfigureTestHarness(
                new ServiceTestHarness<IIdentityAdministrationService>(_harness)
            )
            .UpdateCurrentTime(consumedAtTime);
        var result = await setupUserHarness.Service.SetupUser(
            _validSetupUserCommand with
            {
                SetupToken = setupToken,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();
    }

    private async Task<CognitoUsername> GetCognitoUsername(UserOnboardingRecord record)
    {
        User user =
            await _harness
                .GetClearedContext()
                .Users.FirstOrDefaultAsync(
                    x => x.OnboardingRecord!.SetupToken == record.SetupToken,
                    TestContext.Current.CancellationToken
                )
            ?? throw new InvalidOperationException("Could not find expected user.");
        return user.CognitoUsername;
    }

    private async Task<UserOnboardingRecord> CreateUserOnboardingRecord(
        int createdMinutesInThePast,
        int? consumedMinutesInThePast = null
    )
    {
        var onboardingRecord = await OnboardUserViaInviteWithTimeOffset(createdMinutesInThePast);
        if (consumedMinutesInThePast is { } value)
        {
            await SetupUserWithTimeOffset(onboardingRecord.SetupToken, value);
        }

        return onboardingRecord;
    }

    private IServiceTestHarness<IIdentityAdministrationService> CreateTestHarness(
        AppDbContext? context = null
    )
    {
        return ConfigureTestHarness(
            new ServiceTestHarness<IIdentityAdministrationService>(context ?? Context)
        );
    }

    private IServiceTestHarness<IIdentityAdministrationService> ConfigureTestHarness(
        ServiceTestHarness<IIdentityAdministrationService> harness
    )
    {
        return harness
            .UpdateCurrentTime(_testTime)
            .UpdateCurrentUser(x =>
                x with
                {
                    CognitoUsername = _creator.CognitoUsername,
                    Email = _currentUser,
                }
            )
            .ConfigureServices(services =>
            {
                services
                    .AddOptions<UserOnboardingOptions>()
                    .Configure(options =>
                    {
                        options.SetupTokenExpiryTimeSeconds = (int)
                            _testExpiryTokenTime.TotalSeconds;
                        options.MaxSmsSetupAttempts = 3;
                        options.SmsSetupCooldownSeconds = 30;
                    });
                services.AddSingleton(
                    Options.Create(
                        new CognitoOptions
                        {
                            ClientId = "client-id",
                            Region = "eu-west-2",
                            ServiceUrlOverride = new Uri("https://cognito.example.com"),
                            ClientSecret = "client-secret",
                            UserPoolId = "user-pool-id",
                        }
                    )
                );
                services.AddTransient(_ => _setupLinkCreator);
                services.AddSingleton(_reauthenticationService);
                return services;
            });
    }

    private sealed record LastActiveSnapshot(
        DateTime? User,
        Dictionary<int, DateTime?> Organisations
    );

    private void AddCreatorToCognito(bool mfaSetup) =>
        _harness.Cognito.AddCurrentUser(
            new MockUser
            {
                Username = _creator.CognitoUsername.Value,
                SubjectId = Guid.NewGuid().ToString(),
                Email = _currentUser,
                EmailVerified = true,
                MfaSetup = mfaSetup,
            }
        );

    private AdminSetUserMFAPreferenceRequest[] GetMfaPreferenceRequests() =>
        _harness
            .Cognito.Mock.ReceivedCalls()
            .Where(c =>
                string.Equals(
                    c.GetMethodInfo().Name,
                    nameof(IAmazonCognitoIdentityProvider.AdminSetUserMFAPreferenceAsync),
                    StringComparison.Ordinal
                )
            )
            .Select(c => c.GetArguments()[0])
            .OfType<AdminSetUserMFAPreferenceRequest>()
            .ToArray();
}
