using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Dtos;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using CompleteReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.StepUpTokenDto,
    UKPS.Api.Application.Authentication.Errors.CompleteReauthenticationError
>;
using StartReauthenticationResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.ReauthenticationChallengeDto,
    UKPS.Api.Application.Authentication.Errors.StartReauthenticationError
>;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class ReauthenticationServiceTests : DatabaseTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly CognitoSessionId _otherSession = CognitoSessionId.Parse(
        "other-session"
    );
    private readonly DateTime _testTime = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
    private readonly IServiceTestHarness<IReauthenticationService> _harness;
    private User _user = null!;

    public ReauthenticationServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<IReauthenticationService>(Context)
            .UpdateCurrentTime(_testTime)
            .UpdateSessionAuthenticatedAt(_testTime.AddMinutes(-10))
            .ConfigureServices(services =>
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
                )
            );
    }

    private MockAmazonCognitoIdentityProvider Cognito => _harness.Cognito;

    private string TestUserPassword =>
        Cognito.TestUser.Password
        ?? throw new InvalidOperationException("The mock test user has no password.");

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var userFaker = new UserFaker().RuleFor(
            x => x.CognitoUsername,
            _ => new CognitoUsername() { Value = Cognito.TestUser.Username }
        );
        _user = await AddEntity(userFaker.Generate(), Ct);
        Cognito.SetSoftwareTokenMfa(Cognito.TestUser.Username, enabled: true);
        _harness.UpdateCurrentUser(x => x with { CognitoUsername = _user.CognitoUsername });
    }

    [Theory]
    [InlineData("SOFTWARE_TOKEN_MFA", UkpsChallengeType.MultiFactorAuthenticationRequired)]
    [InlineData("SMS_MFA", UkpsChallengeType.SmsMultiFactorAuthenticationRequired)]
    public async Task Start_WhenPasswordCorrect_ShouldReturnMfaChallengeForCurrentUser(
        string cognitoChallenge,
        UkpsChallengeType expectedChallenge
    )
    {
        ReturnChallengeOnInitiateAuth(new ChallengeNameType(cognitoChallenge), "session-1");

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        ReauthenticationChallengeDto challenge = result.ShouldBeSuccess();
        challenge.ChallengeType.ShouldBe(expectedChallenge);
        challenge.AuthenticationSession.ShouldBe("session-1");
        await Cognito
            .Mock.Received(1)
            .AdminInitiateAuthAsync(
                Arg.Is<AdminInitiateAuthRequest>(r =>
                    r.AuthParameters["USERNAME"] == Cognito.TestUser.Username
                    && r.AuthParameters["PASSWORD"] == TestUserPassword
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(null, UkpsChallengeType.MultiFactorAuthenticationRequired, MfaMethod.Sms)]
    [InlineData(
        MfaMethod.Sms,
        UkpsChallengeType.SmsMultiFactorAuthenticationRequired,
        MfaMethod.AuthenticatorApp
    )]
    public async Task Start_WhenSeveralMfaMethods_ShouldHonourPreferenceAndReturnAlternatives(
        MfaMethod? preference,
        UkpsChallengeType expectedChallenge,
        MfaMethod expectedAlternative
    )
    {
        Cognito.RequireMfaTypeSelection(_user.CognitoUsername, "SOFTWARE_TOKEN_MFA", "SMS_MFA");

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand
            {
                Password = TestUserPassword,
                Preference = preference,
            },
            Ct
        );

        ReauthenticationChallengeDto challenge = result.ShouldBeSuccess();
        challenge.ChallengeType.ShouldBe(expectedChallenge);
        challenge.AlternativeMfaMethods.ShouldBe([expectedAlternative]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_ShouldOnlyOfferMfaResetWhenAPreviousSignInCompletedMfa(
        bool mfaCompleted
    )
    {
        Cognito.RequireMfaTypeSelection(_user.CognitoUsername, "SOFTWARE_TOKEN_MFA", "SMS_MFA");
        await TrackSignIn(_user.Id, mfaCompleted);

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        AuthenticationAction[] expected = mfaCompleted
            ? [MfaMethod.Sms, new AuthenticationAction.AccountRecoveryResetMfaAction()]
            : [MfaMethod.Sms];
        result.ShouldBeSuccess().AlternativeMfaMethods.ShouldBe(expected);
    }

    [Theory]
    [InlineData("SOFTWARE_TOKEN_MFA", true)]
    [InlineData("SMS_MFA", true)]
    [InlineData("SMS_MFA", false)]
    public async Task Start_WhenUserHasOneMfaMethod_ShouldOnlyOfferMfaResetWhenAPreviousSignInCompletedMfa(
        string cognitoChallenge,
        bool mfaCompleted
    )
    {
        ReturnChallengeOnInitiateAuth(new ChallengeNameType(cognitoChallenge), "session-1");
        await TrackSignIn(_user.Id, mfaCompleted);

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        AuthenticationAction[] expected = mfaCompleted
            ? [new AuthenticationAction.AccountRecoveryResetMfaAction()]
            : [];
        result.ShouldBeSuccess().AlternativeMfaMethods.ShouldBe(expected);
    }

    [Fact]
    public async Task Start_WhenOnlyAnotherUserCompletedASignIn_ShouldNotOfferMfaReset()
    {
        Cognito.RequireMfaTypeSelection(_user.CognitoUsername, "SOFTWARE_TOKEN_MFA", "SMS_MFA");
        User otherUser = await AddEntity(new UserFaker().Generate(), Ct);
        await TrackSignIn(otherUser.Id, mfaCompleted: true);

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result.ShouldBeSuccess().AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
    }

    [Fact]
    public async Task Start_WhenPasswordIncorrect_ShouldReturnIncorrectPassword()
    {
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new NotAuthorizedException("Incorrect username or password."));

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = Cognito.InvalidPassword },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<StartReauthenticationError.IncorrectPassword>();
    }

    [Fact]
    public async Task Start_WhenThrottled_ShouldReturnTooManyRequests()
    {
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TooManyRequestsException("Slow down."));

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<StartReauthenticationError.TooManyRequests>();
    }

    // Regression: a TOTP device enrolled through the sign-in MFA_SETUP challenge leaves
    // AdminGetUser's UserMFASettingList empty, but Cognito still challenges for the code.
    [Fact]
    public async Task Start_WhenMfaSettingListEmptyButCognitoChallengesTotp_ShouldReturnChallenge()
    {
        Cognito.SetSoftwareTokenMfa(Cognito.TestUser.Username, enabled: false);
        ReturnChallengeOnInitiateAuth(ChallengeNameType.SOFTWARE_TOKEN_MFA, "session-1");

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result
            .ShouldBeSuccess()
            .ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationRequired);
    }

    [Fact]
    public async Task Start_WhenCognitoSkipsMfa_ShouldFailClosedAndRevokeTheNewSession()
    {
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new AdminInitiateAuthResponse
                {
                    AuthenticationResult = new AuthenticationResultType
                    {
                        AccessToken = "access-token",
                        RefreshToken = Cognito.RefreshToken,
                    },
                }
            );

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<StartReauthenticationError.MultiFactorAuthenticationNotConfigured>();
        _harness.Logs.Entries.ShouldContain(x =>
            x.LogLevel == Microsoft.Extensions.Logging.LogLevel.Error
        );
        await Cognito
            .Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == Cognito.RefreshToken),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Start_WhenSignedInWithoutChallengeAndRequestCancelled_ShouldStillRevokeSession()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        FailingDbContextFactory factory = UseFailingTrackerDatabase();
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(_ =>
            {
                cancellation.Cancel();
                return new AdminInitiateAuthResponse
                {
                    AuthenticationResult = new AuthenticationResultType
                    {
                        AccessToken = "access-token",
                        RefreshToken = Cognito.RefreshToken,
                    },
                };
            });

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            cancellation.Token
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<StartReauthenticationError.MultiFactorAuthenticationNotConfigured>();
        factory.CallCount.ShouldBe(0);
        await Cognito
            .Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == Cognito.RefreshToken),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Start_WhenTrackerDatabaseFails_ShouldStillReturnTheChallengeWithoutMfaReset()
    {
        Cognito.RequireMfaTypeSelection(_user.CognitoUsername, "SOFTWARE_TOKEN_MFA", "SMS_MFA");
        await TrackSignIn(_user.Id, mfaCompleted: true);
        UseFailingTrackerDatabase();

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result.ShouldBeSuccess().AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
    }

    [Fact]
    public async Task Start_WhenMfaSetupChallenge_ShouldReturnMfaNotConfigured()
    {
        ReturnChallengeOnInitiateAuth(ChallengeNameType.MFA_SETUP, "session-1");

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<StartReauthenticationError.MultiFactorAuthenticationNotConfigured>();
    }

    [Fact]
    public async Task Complete_WhenCodeValid_ShouldIssueHashedStepUpTokenAndRevokeCognitoSession()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        dto.StepUpToken.ShouldNotBeNullOrWhiteSpace();
        dto.ExpiresAt.ShouldBe(new DateTimeOffset(_testTime.AddMinutes(5), TimeSpan.Zero));
        UserStepUpToken token = (await ReloadStepUpToken()).ShouldNotBeNull();
        token.TokenHash.ShouldNotBe(dto.StepUpToken);
        token.ExpiresAt.ShouldBe(_testTime.AddMinutes(5));
        await Cognito
            .Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == Cognito.RefreshToken),
                Arg.Any<CancellationToken>()
            );
    }

    // Regression: Complete worked the challenge out again from AdminGetUser, whose
    // UserMFASettingList misses TOTP devices enrolled through MFA_SETUP.
    [Theory]
    [InlineData(UkpsChallengeType.MultiFactorAuthenticationRequired, "SOFTWARE_TOKEN_MFA")]
    [InlineData(UkpsChallengeType.SmsMultiFactorAuthenticationRequired, "SMS_MFA")]
    public async Task Complete_ShouldAnswerTheChallengeStartReturned(
        UkpsChallengeType challengeType,
        string expectedChallengeName
    )
    {
        Cognito.SetSoftwareTokenMfa(Cognito.TestUser.Username, enabled: false);

        (
            await _harness.Service.Complete(
                new CompleteReauthenticationCommand
                {
                    AuthenticationSession = Cognito.ValidAuthenticationSession,
                    Code = Cognito.ValidMfaCode,
                    ChallengeType = challengeType,
                },
                Ct
            )
        ).ShouldBeSuccess();

        await Cognito
            .Mock.Received(1)
            .AdminRespondToAuthChallengeAsync(
                Arg.Is<AdminRespondToAuthChallengeRequest>(r =>
                    r.ChallengeName == expectedChallengeName
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Complete_WhenChallengeTypeIsNotAnMfaCode_ShouldReturnInvalidCode()
    {
        CompleteReauthenticationResult result = await _harness.Service.Complete(
            new CompleteReauthenticationCommand
            {
                AuthenticationSession = Cognito.ValidAuthenticationSession,
                Code = Cognito.ValidMfaCode,
                ChallengeType = UkpsChallengeType.MultiFactorAuthenticationSetupRequired,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();
        await Cognito
            .Mock.DidNotReceive()
            .AdminRespondToAuthChallengeAsync(
                Arg.Any<AdminRespondToAuthChallengeRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Complete_ShouldNotRecordSignIn()
    {
        DateTime? lastActiveBefore = (await ReloadUser()).LastActive;

        (await CompleteWithValidCode()).ShouldBeSuccess();

        (await ReloadUser()).LastActive.ShouldBe(lastActiveBefore);
    }

    [Fact]
    public async Task Complete_WhenCodeInvalid_ShouldReturnInvalidCodeAndIssueNoToken()
    {
        CompleteReauthenticationResult result = await _harness.Service.Complete(
            new CompleteReauthenticationCommand
            {
                AuthenticationSession = Cognito.ValidAuthenticationSession,
                Code = "000000",
                ChallengeType = UkpsChallengeType.MultiFactorAuthenticationRequired,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();
        (await ReloadStepUpToken()).ShouldBeNull();
    }

    [Fact]
    public async Task Complete_WhenSessionInvalid_ShouldReturnInvalidCode()
    {
        CompleteReauthenticationResult result = await _harness.Service.Complete(
            new CompleteReauthenticationCommand
            {
                AuthenticationSession = "unknown-session",
                Code = Cognito.ValidMfaCode,
                ChallengeType = UkpsChallengeType.MultiFactorAuthenticationRequired,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenValid_ShouldNotConsumeTheToken()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeTrue();
        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeTrue();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-the-token")]
    public async Task IsStepUpTokenValid_WhenMissingOrWrong_ShouldFailAndKeepTheRealToken(
        string? token
    )
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.IsStepUpTokenValid(token, Ct)).ShouldBeFalse();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenExpired_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateCurrentTime(_testTime.AddMinutes(5));

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenConsumed_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenIssuedToAnotherUser_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        User otherUser = await AddEntity(new UserFaker().Generate(), Ct);
        _harness.UpdateCurrentUser(x => x with { CognitoUsername = otherUser.CognitoUsername });

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenEarningSessionRevoked_ShouldFail()
    {
        DateTime authenticatedAt = _testTime.AddMinutes(-10);
        _harness.UpdateSessionAuthenticatedAt(authenticatedAt);
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        await SetTokensValidAfter(authenticatedAt);

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task IsStepUpTokenValid_WhenEarnedInAnotherSession_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateSessionId(_otherSession);

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    // Revoking sessions deletes the row, but the browser keeps the cookie.
    [Fact]
    public async Task IsStepUpTokenValid_WhenDeleted_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        await Context.UserStepUpTokens.Where(x => x.UserId == _user.Id).ExecuteDeleteAsync(Ct);

        (await _harness.Service.IsStepUpTokenValid(dto.StepUpToken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenValid_ShouldSucceedOnlyOnce()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
        (await ReloadStepUpToken()).ShouldNotBeNull().ExpiresAt.ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenWrongToken_ShouldFailAndBurnTheRealToken()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken("not-the-token", Ct)).ShouldBeNull();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenExpired_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateCurrentTime(_testTime.AddMinutes(5));

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task TryConsumeStepUpToken_WhenMissing_ShouldFail(string? token)
    {
        (await _harness.Service.TryConsumeStepUpToken(token, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenIssuedToAnotherUser_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        User otherUser = await AddEntity(new UserFaker().Generate(), Ct);
        _harness.UpdateCurrentUser(x => x with { CognitoUsername = otherUser.CognitoUsername });

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenEarnedInAnotherSession_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateSessionId(_otherSession);

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenCurrentUserHasNoRow_ShouldFail()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateCurrentUser(x =>
            x with
            {
                CognitoUsername = new CognitoUsername() { Value = "no-such-user" },
            }
        );

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Complete_WhenCalledAgain_ShouldReplaceTheEarlierToken()
    {
        StepUpTokenDto first = (await CompleteWithValidCode()).ShouldBeSuccess();
        StepUpTokenDto second = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken(first.StepUpToken, Ct)).ShouldBeNull();
        // The failed attempt burns the live token too.
        (await _harness.Service.TryConsumeStepUpToken(second.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task RevokeIssuedTokens_ShouldDeleteTheStepUpToken()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        await Context.RevokeIssuedTokens(_user.Id, _testTime, Ct);

        (await ReloadStepUpToken()).ShouldBeNull();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task RevokeIssuedTokens_WhenOlderRevocationFinishesLast_ShouldKeepLaterCutoff()
    {
        await Context.RevokeIssuedTokens(_user.Id, _testTime, Ct);
        await Context.RevokeIssuedTokens(_user.Id, _testTime.AddMinutes(-5), Ct);

        (await ReloadUser()).TokensValidAfter.ShouldBe(
            new DateTime(
                _testTime.Ticks - (_testTime.Ticks % TimeSpan.TicksPerSecond),
                DateTimeKind.Utc
            )
        );
    }

    // Regression: revoking deleted the loaded token through the change tracker, so a token
    // cleared by another request since the load made the save throw and left sessions live.
    [Fact]
    public async Task RevokeIssuedTokens_WhenTokenClearedSinceLoad_ShouldStillRevoke()
    {
        (await CompleteWithValidCode()).ShouldBeSuccess();
        User user = await ReloadUser(tracked: true);
        await Context.UserStepUpTokens.Where(x => x.UserId == _user.Id).ExecuteDeleteAsync(Ct);

        await Should.NotThrowAsync(() => Context.RevokeIssuedTokens(user.Id, _testTime, Ct));

        (await ReloadUser()).TokensValidAfter.ShouldNotBeNull();
    }

    // Regression: a verification in progress when the session was revoked wrote its token after
    // the revocation's delete, and the token stayed usable.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task TryConsumeStepUpToken_WhenEarningSessionRevoked_ShouldReject(
        int revokedSecondsAfterAuthentication
    )
    {
        DateTime authenticatedAt = _testTime.AddMinutes(-10);
        _harness.UpdateSessionAuthenticatedAt(authenticatedAt);
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        await SetTokensValidAfter(authenticatedAt.AddSeconds(revokedSecondsAfterAuthentication));

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    // Regression: a verification in progress when the session was revoked overwrote a valid
    // token from a newer session.
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Complete_WhenSessionRevoked_ShouldRefuseAndKeepNewerSessionsToken(
        int revokedSecondsAfterAuthentication
    )
    {
        DateTime oldAuthenticatedAt = _testTime.AddMinutes(-10);
        DateTime cutoff = oldAuthenticatedAt.AddSeconds(revokedSecondsAfterAuthentication);
        await SetTokensValidAfter(cutoff);
        _harness.UpdateSessionAuthenticatedAt(cutoff.AddSeconds(1));
        StepUpTokenDto newer = (await CompleteWithValidCode()).ShouldBeSuccess();

        _harness.UpdateSessionId(_otherSession).UpdateSessionAuthenticatedAt(oldAuthenticatedAt);
        (await CompleteWithValidCode())
            .ShouldBeError()
            .ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();

        (await ReloadStepUpToken())
            .ShouldNotBeNull()
            .ExpiresAt.ShouldBe(newer.ExpiresAt.UtcDateTime);
        _harness
            .UpdateSessionId(AuthorisationTestConstants.DefaultCurrentUser.CurrentSessionId)
            .UpdateSessionAuthenticatedAt(cutoff.AddSeconds(1));
        (await _harness.Service.TryConsumeStepUpToken(newer.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenEarnedBySessionAfterRevocation_ShouldAccept()
    {
        DateTime authenticatedAt = _testTime.AddMinutes(-10);
        _harness.UpdateSessionAuthenticatedAt(authenticatedAt);
        await SetTokensValidAfter(authenticatedAt.AddSeconds(-1));
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Complete_WhenSessionIdUnknown_ShouldRefuse()
    {
        _harness.UpdateSessionId(null);

        (await CompleteWithValidCode())
            .ShouldBeError()
            .ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();
        (await ReloadStepUpToken()).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenSessionIdUnknown_ShouldReject()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        _harness.UpdateSessionId(null);

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Complete_WhenAuthTimeUnknownAndSessionsRevoked_ShouldRefuse()
    {
        await SetTokensValidAfter(_testTime);
        _harness.UpdateSessionAuthenticatedAt(null);

        (await CompleteWithValidCode())
            .ShouldBeError()
            .ShouldBeOfType<CompleteReauthenticationError.InvalidCode>();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenAuthTimeUnknownAndSessionsRevoked_ShouldReject()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        await SetTokensValidAfter(_testTime);
        _harness.UpdateSessionAuthenticatedAt(null);

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenAuthTimeUnknownAndNothingRevoked_ShouldAccept()
    {
        _harness.UpdateSessionAuthenticatedAt(null);
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task Complete_WhenCalledAgain_ShouldKeepOneRowWithTheLatestToken()
    {
        (await CompleteWithValidCode()).ShouldBeSuccess();
        StepUpTokenDto second = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.GetClearedContext().UserStepUpTokens.CountAsync(Ct)).ShouldBe(1);
        (await ReloadStepUpToken())
            .ShouldNotBeNull()
            .ExpiresAt.ShouldBe(second.ExpiresAt.UtcDateTime);
    }

    // Regression: the token used to live on app_user, so writing it changed the user's row
    // version and a tracked User could no longer be saved.
    [Fact]
    public async Task StepUpTokenWrites_ShouldNotConflictWithATrackedUser()
    {
        User user = await Context.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)
        ).ShouldNotBeNull();
        await _harness.Service.RestoreStepUpToken(consumed);
        await _harness.Service.ClearStepUpToken(consumed);

        Context.Entry(user).Property(x => x.UpdatedAt).CurrentValue = _testTime;
        await Should.NotThrowAsync(() => Context.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task DeletingUser_ShouldDeleteTheirStepUpToken()
    {
        (await CompleteWithValidCode()).ShouldBeSuccess();

        await Context.Users.Where(x => x.Id == _user.Id).ExecuteDeleteAsync(Ct);

        (await ReloadStepUpToken()).ShouldBeNull();
    }

    [Theory]
    [InlineData(nameof(PasswordResetRequiredException))]
    [InlineData(nameof(UserNotConfirmedException))]
    [InlineData(nameof(UserNotFoundException))]
    public async Task Start_WhenCognitoRefusesTheUser_ShouldReturnIncorrectPassword(
        string exceptionName
    )
    {
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(CreateCognitoException(exceptionName));

        StartReauthenticationResult result = await _harness.Service.Start(
            new StartReauthenticationCommand { Password = TestUserPassword },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<StartReauthenticationError.IncorrectPassword>();
    }

    [Theory]
    [InlineData(nameof(ExpiredCodeException), typeof(CompleteReauthenticationError.InvalidCode))]
    [InlineData(
        nameof(PasswordResetRequiredException),
        typeof(CompleteReauthenticationError.InvalidCode)
    )]
    [InlineData(
        nameof(InvalidParameterException),
        typeof(CompleteReauthenticationError.InvalidCode)
    )]
    [InlineData(
        nameof(TooManyFailedAttemptsException),
        typeof(CompleteReauthenticationError.TooManyRequests)
    )]
    [InlineData(
        nameof(LimitExceededException),
        typeof(CompleteReauthenticationError.TooManyRequests)
    )]
    public async Task Complete_WhenCognitoThrows_ShouldMapToAnError(
        string exceptionName,
        Type expectedError
    )
    {
        Cognito
            .Mock.AdminRespondToAuthChallengeAsync(
                Arg.Any<AdminRespondToAuthChallengeRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(CreateCognitoException(exceptionName));

        CompleteReauthenticationResult result = await CompleteWithValidCode();

        result.ShouldBeError().ShouldBeOfType(expectedError);
        (await ReloadStepUpToken()).ShouldBeNull();
    }

    [Fact]
    public async Task Complete_WhenUserChangedSinceLoaded_ShouldStillIssueToken()
    {
        IReauthenticationService service = _harness.Service;
        await TrackStaleCopyOfUser();

        StepUpTokenDto dto = (
            await service.Complete(
                new CompleteReauthenticationCommand
                {
                    AuthenticationSession = Cognito.ValidAuthenticationSession,
                    Code = Cognito.ValidMfaCode,
                    ChallengeType = UkpsChallengeType.MultiFactorAuthenticationRequired,
                },
                Ct
            )
        ).ShouldBeSuccess();

        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task TryConsumeStepUpToken_WhenUserChangedSinceIssued_ShouldSucceed()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        IReauthenticationService service = _harness.Service;
        await TrackStaleCopyOfUser();

        (await service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
        (await ReloadStepUpToken()).ShouldNotBeNull().ExpiresAt.ShouldBeNull();
    }

    [Fact]
    public async Task RestoreStepUpToken_ShouldLetTheTokenBeUsedAgainWithItsOriginalExpiry()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)
        ).ShouldNotBeNull();

        (await _harness.Service.RestoreStepUpToken(consumed)).ShouldBeTrue();

        (await ReloadStepUpToken()).ShouldNotBeNull().ExpiresAt.ShouldBe(dto.ExpiresAt.UtcDateTime);
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task RestoreStepUpToken_WhenAnotherTokenIssuedSince_ShouldKeepTheNewerToken()
    {
        StepUpTokenDto first = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(first.StepUpToken, Ct)
        ).ShouldNotBeNull();
        StepUpTokenDto second = (await CompleteWithValidCode()).ShouldBeSuccess();

        (await _harness.Service.RestoreStepUpToken(consumed)).ShouldBeFalse();

        (await _harness.Service.TryConsumeStepUpToken(second.StepUpToken, Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task RestoreStepUpToken_WhenSessionsRevokedSince_ShouldNotRestore()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)
        ).ShouldNotBeNull();
        await Context.RevokeIssuedTokens(_user.Id, _testTime, Ct);

        (await _harness.Service.RestoreStepUpToken(consumed)).ShouldBeFalse();

        (await ReloadStepUpToken()).ShouldBeNull();
    }

    // Regression: the slot was empty and TokensValidAfter unchanged, so the older token came back.
    [Fact]
    public async Task RestoreStepUpToken_WhenANewerTokenWasIssuedAndConsumedSince_ShouldNotRestore()
    {
        StepUpTokenDto first = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(first.StepUpToken, Ct)
        ).ShouldNotBeNull();
        StepUpTokenDto second = (await CompleteWithValidCode()).ShouldBeSuccess();
        (await _harness.Service.TryConsumeStepUpToken(second.StepUpToken, Ct)).ShouldNotBeNull();

        (await _harness.Service.RestoreStepUpToken(consumed)).ShouldBeFalse();

        (await _harness.Service.TryConsumeStepUpToken(first.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task ClearStepUpToken_ShouldClearARestoredToken()
    {
        StepUpTokenDto dto = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)
        ).ShouldNotBeNull();
        await _harness.Service.RestoreStepUpToken(consumed);

        await _harness.Service.ClearStepUpToken(consumed);

        (await ReloadStepUpToken()).ShouldBeNull();
        (await _harness.Service.TryConsumeStepUpToken(dto.StepUpToken, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task ClearStepUpToken_WhenAnotherTokenIssuedSince_ShouldKeepTheNewerToken()
    {
        StepUpTokenDto first = (await CompleteWithValidCode()).ShouldBeSuccess();
        ConsumedStepUpToken consumed = (
            await _harness.Service.TryConsumeStepUpToken(first.StepUpToken, Ct)
        ).ShouldNotBeNull();
        StepUpTokenDto second = (await CompleteWithValidCode()).ShouldBeSuccess();

        await _harness.Service.ClearStepUpToken(consumed);

        (await _harness.Service.TryConsumeStepUpToken(second.StepUpToken, Ct)).ShouldNotBeNull();
    }

    // Leaves a tracked User in the shared context, then changes the row behind it, so its row
    // version (xmin) is stale: as when another request updates the user mid-flight.
    private async Task TrackStaleCopyOfUser()
    {
        await Context.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.LastActive, (DateTime?)_testTime.AddMinutes(-1)),
                Ct
            );
    }

    private static Exception CreateCognitoException(string name) =>
        name switch
        {
            nameof(PasswordResetRequiredException) => new PasswordResetRequiredException(name),
            nameof(UserNotConfirmedException) => new UserNotConfirmedException(name),
            nameof(UserNotFoundException) => new UserNotFoundException(name),
            nameof(ExpiredCodeException) => new ExpiredCodeException(name),
            nameof(InvalidParameterException) => new InvalidParameterException(name),
            nameof(TooManyFailedAttemptsException) => new TooManyFailedAttemptsException(name),
            nameof(LimitExceededException) => new LimitExceededException(name),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, null),
        };

    private FailingDbContextFactory UseFailingTrackerDatabase()
    {
        var factory = new FailingDbContextFactory();
        _harness.ConfigureServices(services =>
            services.AddSingleton<IDbContextFactory<AppDbContext>>(factory)
        );
        return factory;
    }

    private async Task TrackSignIn(int userId, bool mfaCompleted)
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            userId,
            "previous-session",
            _harness.CurrentTime
        );
        if (mfaCompleted)
        {
            (
                await _harness.PasswordSignIns.TrackMfaCompleted(userId, "previous-session")
            ).ShouldBeTrue();
        }
    }

    private Task<CompleteReauthenticationResult> CompleteWithValidCode() =>
        _harness.Service.Complete(
            new CompleteReauthenticationCommand
            {
                AuthenticationSession = Cognito.ValidAuthenticationSession,
                Code = Cognito.ValidMfaCode,
                ChallengeType = UkpsChallengeType.MultiFactorAuthenticationRequired,
            },
            Ct
        );

    private void ReturnChallengeOnInitiateAuth(ChallengeNameType challenge, string session)
    {
        Cognito
            .Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                new AdminInitiateAuthResponse { ChallengeName = challenge, Session = session }
            );
    }

    // Moves the cutoff without deleting the token, as when a token is written after the delete.
    private async Task SetTokensValidAfter(DateTime cutoff) =>
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.TokensValidAfter, cutoff), Ct);

    private async Task<UserStepUpToken?> ReloadStepUpToken() =>
        await _harness
            .GetClearedContext()
            .UserStepUpTokens.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == _user.Id, Ct);

    private async Task<User> ReloadUser(bool tracked = false)
    {
        IQueryable<User> users = _harness.GetClearedContext().Users.Include(x => x.StepUpToken);
        return await (tracked ? users : users.AsNoTracking()).SingleAsync(
            x => x.Id == _user.Id,
            Ct
        );
    }
}
