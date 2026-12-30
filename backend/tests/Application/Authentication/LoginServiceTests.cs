using System.Data.Common;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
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
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.Users;
using UKPS.Api.Application.Users.Errors;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;
using UKPS.Api.Tests.Utilities.Data;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;
using LoginResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.InternalServices.Identity.InitiateAuthenticationError
>;
using RefreshResult = UKPS.Api.Application.Common.Result<
    UKPS.Api.Application.Authentication.Dtos.AuthenticationCredentialsDto,
    UKPS.Api.Application.Authentication.Errors.RefreshAuthenticationTokenError
>;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class LoginServiceTests : DatabaseTestBase
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly IServiceTestHarness<ILoginService> _harness;

    private readonly DateTime _testTime = new DateTime(2022, 10, 11, 12, 14, 48, DateTimeKind.Utc);
    private LoginRequest _defaultLoginRequest = null!;
    private RespondToMultiFactorAuthenticationChallengeCommand _defaultResponseToMfaCommand = null!;
    private User _user = null!;
    private readonly IUserService _userServiceMock = Substitute.For<IUserService>();

    public LoginServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<ILoginService>(Context)
            .UpdateCurrentTime(_testTime)
            .ConfigureServices(services =>
            {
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
                services.AddSingleton(_userServiceMock);
                return services;
            });
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        var testUser = _harness.Cognito.TestUser;
        var userFaker = new UserFaker().RuleFor(
            x => x.CognitoUsername,
            _ => new CognitoUsername() { Value = testUser.Username }
        );
        _user = await AddEntity(userFaker.Generate(), TestContext.Current.CancellationToken);
        _defaultLoginRequest = new LoginRequest()
        {
            Username = _user.WorkEmail,
            Password =
                testUser.Password
                ?? throw new InvalidOperationException("The test users password is not set."),
        };
        _defaultResponseToMfaCommand = new RespondToMultiFactorAuthenticationChallengeCommand()
        {
            Username = _user.WorkEmail,
            Code = _harness.Cognito.ValidMfaCode,
            AuthenticationSession = "authentication-session",
        };
    }

    [Fact]
    public async Task Login_ShouldRespondWithAChallenge()
    {
        LoginResult loginResult = await _harness.Service.Login(
            _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );
        loginResult.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Challenge>();
    }

    [Fact]
    public async Task Login_WhenUserUsesSms_ShouldRespondWithAnSmsMfaChallenge()
    {
        await _harness.Cognito.Mock.AdminUpdateUserAttributesAsync(
            new AdminUpdateUserAttributesRequest
            {
                UserPoolId = "eu-west-2_test123",
                Username = _harness.Cognito.TestUser.Username,
                UserAttributes =
                [
                    new AttributeType { Name = "phone_number", Value = "+447700900123" },
                ],
            },
            TestContext.Current.CancellationToken
        );

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
    }

    [Fact]
    public async Task Login_WhenMfaResetIsPendingWithAnUnconfirmedPhoneNumber_ShouldRemoveItAndOfferSetupAgain()
    {
        await _harness.GetClearedContext().MarkMfaResetPending(_user.Id, Ct);
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationSetupRequired);
        challenge.OtpAuthUri.ShouldNotBeNull();
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeFalse();
    }

    [Fact]
    public async Task Login_WhenOnboardingWithAnUnconfirmedPhoneNumber_ShouldRemoveItAndOfferSetupAgain()
    {
        await AddMembershipAwaitingSetup();
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationSetupRequired);
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_WhenSmsMfaIsConfirmed_ShouldKeepThePhoneNumber(bool hasMembership)
    {
        if (hasMembership)
        {
            await AddMemberships(UserOrgStatus.Active);
        }
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeTrue();
    }

    [Fact]
    public async Task Login_WhenMfaResetIsPendingAndPasswordIsIncorrect_ShouldKeepThePhoneNumber()
    {
        await _harness.GetClearedContext().MarkMfaResetPending(_user.Id, Ct);
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        LoginResult result = await _harness.Service.Login(
            _defaultLoginRequest with
            {
                Password = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeTrue();
    }

    [Fact]
    public async Task Login_WhenUserMustSelectAnMfaTypeAndPrefersSms_ShouldRespondWithAnSmsMfaChallenge()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Preference = MfaMethod.Sms,
            }
        );

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBe([MfaMethod.AuthenticatorApp]);
        await ShouldHaveAnsweredSelectMfaTypeWith("SMS_MFA");
    }

    [Fact]
    public async Task Login_WhenUserMustSelectAnMfaTypeAndPrefersTheAuthenticatorApp_ShouldRespondWithAnAuthenticatorAppChallenge()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Preference = MfaMethod.AuthenticatorApp,
            }
        );

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
        await ShouldHaveAnsweredSelectMfaTypeWith("SOFTWARE_TOKEN_MFA");
    }

    [Fact]
    public async Task Login_WhenUserMustSelectAnMfaTypeWithoutAPreference_ShouldDefaultToTheAuthenticatorApp()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
        await ShouldHaveAnsweredSelectMfaTypeWith("SOFTWARE_TOKEN_MFA");
    }

    [Fact]
    public async Task Login_WhenThePreferredMfaMethodIsNotSelectable_ShouldFallBackToAnAvailableMethod()
    {
        RequireMfaTypeSelection("SMS_MFA");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Preference = MfaMethod.AuthenticatorApp,
            }
        );

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBeEmpty();
        await ShouldHaveAnsweredSelectMfaTypeWith("SMS_MFA");
    }

    [Fact]
    public async Task Login_WhenSelectableMfaTypesIncludeUnsupportedMethods_ShouldIgnoreThem()
    {
        RequireMfaTypeSelection("EMAIL_OTP", "SMS_MFA");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBeEmpty();
    }

    [Fact]
    public async Task Login_WhenNoSelectableMfaTypeIsSupported_ShouldThrow()
    {
        RequireMfaTypeSelection("EMAIL_OTP");

        await Should.ThrowAsync<NotSupportedException>(() =>
            _harness.Service.Login(_defaultLoginRequest, Ct)
        );
    }

    [Fact]
    public async Task Login_WhenNoMfaTypeSelectionIsRequired_ShouldNotReturnAlternativeMfaMethods()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Preference = MfaMethod.Sms,
            }
        );

        challenge.AlternativeMfaMethods.ShouldBeNull();
    }

    [Fact]
    public async Task Login_WhenAPreviousSignInWasCompleted_ShouldOfferMfaReset()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");
        await CompleteFullLogin();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.AlternativeMfaMethods.ShouldBe([
            MfaMethod.Sms,
            new AuthenticationAction.AccountRecoveryResetMfaAction(),
        ]);
    }

    [Fact]
    public async Task Login_WhenUserHasOneMfaMethodAndAPreviousSignInWasCompleted_ShouldOfferOnlyMfaReset()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        await CompleteFullLogin();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.SmsMultiFactorAuthenticationRequired);
        challenge.AlternativeMfaMethods.ShouldBe([
            new AuthenticationAction.AccountRecoveryResetMfaAction(),
        ]);
    }

    [Fact]
    public async Task Login_WhenMfaIsNotSetUpAndAPreviousSignInWasCompleted_ShouldNotOfferMfaReset()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "previous-session",
            _harness.CurrentTime
        );
        (
            await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "previous-session")
        ).ShouldBeTrue();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationSetupRequired);
        challenge.AlternativeMfaMethods.ShouldBeNull();
    }

    [Fact]
    public async Task Login_WhenThePreviousSignInDidNotCompleteMfa_ShouldNotOfferMfaReset()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");
        await AttemptLoginAndGetChallenge();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
    }

    [Theory]
    [InlineData(-1, true)]
    [InlineData(1, false)]
    public async Task Login_WhenThePasswordHasChanged_ShouldOnlyOfferMfaResetForSignInsSinceTheChange(
        int passwordChangedOffsetHours,
        bool shouldOfferReset
    )
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");
        await CompleteFullLogin();
        // Set directly because changing the password also deletes the old attempts.
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(
                s =>
                    s.SetProperty(
                        x => x.PasswordChangedAt,
                        _testTime.AddHours(passwordChangedOffsetHours)
                    ),
                Ct
            );

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge
            .AlternativeMfaMethods.ShouldNotBeNull()
            .Contains(new AuthenticationAction.AccountRecoveryResetMfaAction())
            .ShouldBe(shouldOfferReset);
    }

    [Fact]
    public async Task Login_WhenTrackerDatabaseFails_ShouldStillReturnTheChallengeWithoutMfaReset()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");
        await CompleteFullLogin();
        UseFailingTrackerDatabase();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.AlternativeMfaMethods.ShouldBe([MfaMethod.Sms]);
    }

    [Fact]
    public async Task Login_WhenPasswordIncorrect_ShouldNotQueryTheTracker()
    {
        FailingDbContextFactory factory = UseFailingTrackerDatabase();
        _harness
            .Cognito.Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new NotAuthorizedException("Incorrect username or password."));

        LoginResult result = await _harness.Service.Login(_defaultLoginRequest, Ct);

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
        factory.CallCount.ShouldBe(0);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenTrackerDatabaseFails_ShouldStillSignIn()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        FailingDbContextFactory factory = UseFailingTrackerDatabase();

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
            },
            Ct
        );

        result.ShouldBeSuccess();
        // Only TrackMfaCompleted.
        factory.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_AfterSelectingSms_ShouldReturnSuccessfulLogin()
    {
        RequireMfaTypeSelection("SMS_MFA", "SOFTWARE_TOKEN_MFA");
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Preference = MfaMethod.Sms,
            }
        );

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                MfaMethod = MfaMethod.Sms,
            },
            Ct
        );

        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData((int)MfaMethod.Sms, "SMS_MFA", "SMS_MFA_CODE")]
    [InlineData((int)MfaMethod.AuthenticatorApp, "SOFTWARE_TOKEN_MFA", "SOFTWARE_TOKEN_MFA_CODE")]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenMfaMethodIsGiven_ShouldRespondToThatChallengeWithoutLookingUpTheUser(
        int mfaMethod,
        string expectedChallengeName,
        string expectedCodeKey
    )
    {
        await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = _harness.Cognito.ValidAuthenticationSession,
                MfaMethod = (MfaMethod)mfaMethod,
            },
            Ct
        );

        await _harness
            .Cognito.Mock.Received(1)
            .AdminRespondToAuthChallengeAsync(
                Arg.Is<AdminRespondToAuthChallengeRequest>(r =>
                    r.ChallengeName == expectedChallengeName
                    && r.ChallengeResponses[expectedCodeKey] == _harness.Cognito.ValidMfaCode
                ),
                Arg.Any<CancellationToken>()
            );
        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminGetUserAsync(Arg.Any<AdminGetUserRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenMfaMethodIsOmittedAndUserUsesSms_ShouldInferSms()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = _harness.Cognito.ValidAuthenticationSession,
            },
            Ct
        );

        result.ShouldBeSuccess();
        await _harness
            .Cognito.Mock.Received(1)
            .AdminRespondToAuthChallengeAsync(
                Arg.Is<AdminRespondToAuthChallengeRequest>(r =>
                    r.ChallengeName == ChallengeNameType.SMS_MFA
                    && r.ChallengeResponses.ContainsKey("SMS_MFA_CODE")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeAndSessionAreCorrect_ShouldReturnSuccessfulLogin()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessfulLoginAndPendingEmail_ShouldCallCompletePendingEmail()
    {
        _userServiceMock
            .UpdateEmailToCompletePendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result<UpdateEmailToCompletePendingEmailError>.Ok());

        var newEmail = "pending@email.com";
        await RequestEmailChange(newEmail, new DateTime(2022, 2, 11, 12, 12, 0, DateTimeKind.Utc));

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Username = newEmail,
            }
        );

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                Username = newEmail,
                AuthenticationSession = challenge.AuthenticationSession,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeSuccess();

        await _userServiceMock
            .Received(1)
            .UpdateEmailToCompletePendingEmailChange(_user.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessfulLoginAndPendingEmailRequiresVerification_ShouldReturnRequiresVerificationError()
    {
        _userServiceMock
            .UpdateEmailToCompletePendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UpdateEmailToCompletePendingEmailError>.Err(
                    new UpdateEmailToCompletePendingEmailError.NotVerified()
                )
            );

        var newEmail = "pending@email.com";
        await RequestEmailChange(newEmail, DateTime.UtcNow);

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Username = newEmail,
            }
        );

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                Username = newEmail,
                AuthenticationSession = challenge.AuthenticationSession,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.VerificationRequired>();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessfulLoginAndPendingEmailHasTimedOut_ShouldReturnPendingEmailExpiredError()
    {
        _userServiceMock
            .UpdateEmailToCompletePendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UpdateEmailToCompletePendingEmailError>.Err(
                    new UpdateEmailToCompletePendingEmailError.PendingEmailExpired()
                )
            );

        var newEmail = "pending@email.com";
        await RequestEmailChange(newEmail, DateTime.UtcNow);

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Username = newEmail,
            }
        );

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                Username = newEmail,
                AuthenticationSession = challenge.AuthenticationSession,
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.PendingEmailExpired>();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPendingEmailHasTimedOut_ShouldNotTrackTheSignIn()
    {
        _userServiceMock
            .UpdateEmailToCompletePendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UpdateEmailToCompletePendingEmailError>.Err(
                    new UpdateEmailToCompletePendingEmailError.PendingEmailExpired()
                )
            );

        var newEmail = "pending@email.com";
        await RequestEmailChange(newEmail, DateTime.UtcNow);

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Username = newEmail,
            }
        );

        _ = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                Username = newEmail,
                AuthenticationSession = challenge.AuthenticationSession,
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .CompletedSignInAfter(null)
            .ShouldBeFalse();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeIsIncorrect_ShouldReturnError()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                Code = "incorrect-code",
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_SessionIsIncorrect_ShouldReturnError()
    {
        InitiateAuthenticationError.Challenge _ = await AttemptLoginAndGetChallenge();
        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = "incorrect-session",
            },
            TestContext.Current.CancellationToken
        );
        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
    }

    [Fact]
    public async Task Login_WhenMfaIsNotSetUp_ShouldReturnASetupChallengeWithAnOtpAuthUri()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationSetupRequired);
        challenge.OtpAuthUri.ShouldNotBeNull();
        challenge.OtpAuthUri.Scheme.ShouldBe("otpauth");
        challenge.OtpAuthUri.Query.ShouldContain("secret=JBSWY3DPEHPK3PXP");
        await _harness
            .Cognito.Mock.Received(1)
            .AssociateSoftwareTokenAsync(
                Arg.Any<AssociateSoftwareTokenRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Login_WhenMfaIsNotSetUp_ShouldReturnTheSessionFromTheSoftwareTokenAssociation()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        // The setup challenge must be answered with the session from AssociateSoftwareToken,
        // not the one from the initial authentication.
        await _harness
            .Cognito.Mock.Received(1)
            .AssociateSoftwareTokenAsync(
                Arg.Is<AssociateSoftwareTokenRequest>(x =>
                    !string.Equals(
                        x.Session,
                        challenge.AuthenticationSession,
                        StringComparison.Ordinal
                    )
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenCodeAndSessionAreCorrect_ShouldReturnSuccessfulLogin()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        _harness
            .Cognito.Users.Single(x =>
                string.Equals(
                    x.Username,
                    _harness.Cognito.TestUser.Username,
                    StringComparison.Ordinal
                )
            )
            .MfaSetup.ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenUserLeftSignUpBeforeSettingUpMfa_ShouldFinaliseSetupAndSelectTheOrganisation()
    {
        UserOrgMembership membership = await AddMembershipAwaitingSetup();
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        UserOrgMembership saved = await Context
            .UserOrgMemberships.AsNoTracking()
            .SingleAsync(x => x.Id == membership.Id, Ct);
        saved.Status.ShouldBe(UserOrgMembershipStatus.Active);
        saved.IsSelectedAsCurrentOrganisation.ShouldBeTrue();
        await AssertEmailMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSetupIsAlreadyComplete_ShouldNotMarkEmailAsVerified()
    {
        await AddMemberships(UserOrgStatus.Active);
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        await AssertEmailNotMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSuccessful_ShouldEnableTheAuthenticatorApp()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
            CreateSetupCommand(challenge),
            Ct
        );

        await _harness
            .Cognito.Mock.Received(1)
            .AdminSetUserMFAPreferenceAsync(
                Arg.Is<AdminSetUserMFAPreferenceRequest>(r =>
                    r.Username == _harness.Cognito.TestUser.Username
                    && r.SoftwareTokenMfaSettings.Enabled == true
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSettingThePreferenceFails_ShouldStillSucceed()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        _harness
            .Cognito.Mock.AdminSetUserMFAPreferenceAsync(
                Arg.Any<AdminSetUserMFAPreferenceRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Throws(new AmazonCognitoIdentityProviderException("boom"));

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        await ShouldHaveNoMfaUpdatedAudits();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSuccessful_ShouldAddMfaUpdatedAudit()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
            CreateSetupCommand(challenge),
            Ct
        );

        UserAudit audit = (
            await _harness
                .GetClearedContext()
                .UserAudits.Where(x => x.EventType == IamEventType.MfaUpdated)
                .ToListAsync(Ct)
        ).ShouldHaveSingleItem();
        audit.UserId.ShouldBe(_user.Id);
        audit.UpdatedBy.ShouldBe(_user.Id);
        audit.UpdatedAt.ShouldBe(_testTime);
        audit.NewValue.ShouldBe(nameof(MfaMethod.AuthenticatorApp));
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenCodeIsIncorrect_ShouldNotSetMfaPreference()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
            CreateSetupCommand(challenge) with
            {
                Code = "000000",
            },
            Ct
        );

        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminSetUserMFAPreferenceAsync(
                Arg.Any<AdminSetUserMFAPreferenceRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSuccessful_ShouldRecordLastActive()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
            CreateSetupCommand(challenge),
            Ct
        );

        (await GetLastActive()).ShouldBe(_testTime);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenMfaResetIsPending_ShouldCompleteTheReset()
    {
        await _harness.GetClearedContext().MarkMfaResetPending(_user.Id, Ct);
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        User saved = await _harness
            .GetClearedContext()
            .Users.AsNoTracking()
            .SingleAsync(x => x.Id == _user.Id, Ct);
        saved.IsMfaResetPending.ShouldBeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSmsSetupWasAbandoned_ShouldRemoveTheUnconfirmedPhoneNumber(
        bool isReset
    )
    {
        await AddMembershipForMfaSetup(isReset);
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeFalse();
        await _harness
            .Cognito.Mock.Received()
            .AdminSetUserMFAPreferenceAsync(
                Arg.Is<AdminSetUserMFAPreferenceRequest>(r => r.SMSMfaSettings.Enabled == false),
                Arg.Any<CancellationToken>()
            );
        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminSetUserMFAPreferenceAsync(
                Arg.Is<AdminSetUserMFAPreferenceRequest>(r => r.SMSMfaSettings.Enabled == true),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenTheUnconfirmedPhoneNumberCannotBeRemoved_ShouldNotCompleteTheReset()
    {
        await AddMembershipForMfaSetup(isReset: true);
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        _harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TooManyRequestsException("Slow down"));

        await Should.ThrowAsync<TooManyRequestsException>(() =>
            _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            )
        );

        User saved = await _harness
            .GetClearedContext()
            .Users.AsNoTracking()
            .SingleAsync(x => x.Id == _user.Id, Ct);
        saved.IsMfaResetPending.ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSmsWasConfirmedMeanwhile_ShouldKeepThePhoneNumber()
    {
        await AddMemberships(UserOrgStatus.Active);
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        _harness.Cognito.MarkPhoneNumberAsVerified(_user.CognitoUsername);

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        _harness.Cognito.HasPhoneNumber(_user.CognitoUsername).ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenCodeIsIncorrect_ShouldReturnUnauthorisedAndNotFinaliseSetup()
    {
        UserOrgMembership membership = await AddMembershipAwaitingSetup();
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge) with
                {
                    Code = "000000",
                },
                Ct
            );

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
        UserOrgMembership saved = await Context
            .UserOrgMemberships.AsNoTracking()
            .SingleAsync(x => x.Id == membership.Id, Ct);
        saved.Status.ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenUserHasMembershipAwaitingSetup_ShouldFinaliseSetupAndMarkEmailAsVerified()
    {
        UserOrgMembership membership = await AddMembershipAwaitingSetup();

        await CompleteFullLogin();

        (await GetMembershipStatus(membership)).ShouldBe(UserOrgMembershipStatus.Active);
        await AssertEmailMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenUserHasMembershipAwaitingSetup_ShouldAuditTheMembershipStatusChange()
    {
        UserOrgMembership membership = await AddMembershipAwaitingSetup();

        await CompleteFullLogin();

        UserAudit audit = await _harness
            .GetClearedContext()
            .UserAudits.SingleAsync(
                a =>
                    a.UserId == _user.Id
                    && a.OrganisationId == membership.OrganisationId
                    && a.EventType == IamEventType.StatusChanged,
                Ct
            );
        audit.FieldPath.ShouldBe(UserAuditFieldPaths.MembershipStatus);
        audit.OldValue.ShouldBe(nameof(UserOrgMembershipStatus.AwaitingSetup));
        audit.NewValue.ShouldBe(nameof(UserOrgMembershipStatus.Active));
        audit.UpdatedAt.ShouldBe(_testTime);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSetupIsAlreadyComplete_ShouldNotMarkEmailAsVerified()
    {
        await AddMemberships(UserOrgStatus.Active);

        await CompleteFullLogin();

        await AssertEmailNotMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeIsIncorrect_ShouldNotFinaliseSetup()
    {
        UserOrgMembership membership = await AddMembershipAwaitingSetup();
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                Code = "incorrect-code",
            },
            Ct
        );

        (await GetMembershipStatus(membership)).ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
        await AssertEmailNotMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPendingEmailRequiresVerification_ShouldNotFinaliseSetup()
    {
        _userServiceMock
            .UpdateEmailToCompletePendingEmailChange(Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(
                Result<UpdateEmailToCompletePendingEmailError>.Err(
                    new UpdateEmailToCompletePendingEmailError.NotVerified()
                )
            );
        var newEmail = "pending@email.com";
        // Must precede the awaiting-setup membership: email changes are refused while setup is pending.
        await RequestEmailChange(newEmail, DateTime.UtcNow);
        UserOrgMembership membership = await AddMembershipAwaitingSetup();

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Username = newEmail,
            }
        );

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                Username = newEmail,
                AuthenticationSession = challenge.AuthenticationSession,
            },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.VerificationRequired>();
        (await GetMembershipStatus(membership)).ShouldBe(UserOrgMembershipStatus.AwaitingSetup);
        await AssertEmailNotMarkedAsVerified();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSessionIsInvalid_ShouldReturnUnauthorised()
    {
        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                new RespondToMultiFactorAuthenticationSetupChallengeCommand
                {
                    Username = _user.WorkEmail,
                    Code = _harness.Cognito.ValidMfaCode,
                    AuthenticationSession = "invalid-session",
                },
                Ct
            );

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenUserDoesNotExist_ShouldReturnUnauthorised()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge) with
                {
                    Username = "nobody@example.com",
                },
                Ct
            );

        result.ShouldBeError().ShouldBeOfType<InitiateAuthenticationError.Unauthorised>();
    }

    [Fact]
    public async Task RefreshAuthenticationToken_ShouldReturnRefreshedAuthenticationCredentials()
    {
        AuthenticationCredentialsDto credentials = await CompleteFullLogin();
        RefreshResult result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = credentials.RefreshToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task RefreshAuthenticationToken_WhenRefreshTokenIsInvalid_ShouldReturnCredentialsRejected()
    {
        AuthenticationCredentialsDto _ = await CompleteFullLogin();
        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = "invalid-token" },
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<RefreshAuthenticationTokenError.CredentialsRejected>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RefreshAuthenticationToken_WhenRefreshTokenIsMissing_ShouldReturnCredentialsRejectedWithoutCallingCognito(
        string refreshToken
    )
    {
        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = refreshToken },
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<RefreshAuthenticationTokenError.CredentialsRejected>();
        await _harness
            .Cognito.Mock.DidNotReceive()
            .GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task RefreshAuthenticationToken_WhenRefreshTokenIsReused_ShouldReturnCredentialsRejected()
    {
        _harness
            .Cognito.Mock.GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new RefreshTokenReuseException("Refresh token has been reused."));

        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = "reused-token" },
            Ct
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<RefreshAuthenticationTokenError.CredentialsRejected>();
    }

    public static TheoryData<Exception> RefreshFailuresUnrelatedToTheToken =>
        new()
        {
            new TooManyRequestsException("Rate exceeded"),
            new InternalErrorException("Internal error"),
            new NotAuthorizedException("Unable to verify secret hash for client test-client"),
            new HttpRequestException("Connection refused"),
        };

    [Theory]
    [MemberData(nameof(RefreshFailuresUnrelatedToTheToken))]
    public async Task RefreshAuthenticationToken_WhenCognitoFailsForAnotherReason_ShouldReturnUnavailable(
        Exception exception
    )
    {
        _harness
            .Cognito.Mock.GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(exception);

        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = "refresh-token" },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<RefreshAuthenticationTokenError.Unavailable>();
    }

    [Fact]
    public async Task RefreshAuthenticationToken_WhenCognitoReturnsNoAuthenticationResult_ShouldReturnUnavailable()
    {
        _harness
            .Cognito.Mock.GetTokensFromRefreshTokenAsync(
                Arg.Any<GetTokensFromRefreshTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new GetTokensFromRefreshTokenResponse());

        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = "refresh-token" },
            Ct
        );

        result.ShouldBeError().ShouldBeOfType<RefreshAuthenticationTokenError.Unavailable>();
    }

    [Fact]
    public async Task SignOut_ShouldRevokeTheRefreshToken()
    {
        AuthenticationCredentialsDto credentials = await CompleteFullLogin();

        await _harness.Service.SignOut(credentials.RefreshToken);

        var result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = credentials.RefreshToken },
            TestContext.Current.CancellationToken
        );

        result
            .ShouldBeError()
            .ShouldBeOfType<RefreshAuthenticationTokenError.CredentialsRejected>();
    }

    [Fact]
    public async Task SignOut_WhenRefreshTokenIsInvalid_ShouldCompleteSuccessfully()
    {
        Exception? exception = await Record.ExceptionAsync(() =>
            _harness.Service.SignOut("invalid-token")
        );

        exception.ShouldBeNull();
    }

    [Theory]
    [InlineData("refresh-token")]
    [InlineData("")]
    public async Task SignOut_ShouldDeleteOnlyTheCurrentUsersStepUpToken(string refreshToken)
    {
        User otherUser = await AddEntity(new UserFaker().Generate(), Ct);
        await AddStepUpToken(_user.Id, _currentSession);
        await AddStepUpToken(otherUser.Id, _currentSession);
        SignInTo(_currentSession);

        await _harness.Service.SignOut(refreshToken);

        (await GetStepUpTokenUserIds()).ShouldBe([otherUser.Id]);
    }

    [Fact]
    public async Task SignOut_WhenStepUpTokenEarnedInAnotherSession_ShouldKeepIt()
    {
        await AddStepUpToken(_user.Id, _currentSession);
        SignInTo(CognitoSessionId.Parse("another-session"));

        await _harness.Service.SignOut("refresh-token");

        (await GetStepUpTokenUserIds()).ShouldBe([_user.Id]);
    }

    [Fact]
    public async Task SignOut_WhenStepUpTokenDeletionFails_ShouldLogAndStillRevokeTheRefreshToken()
    {
        await using var failingContext = Fixture.CreateContext(new FailingCommandInterceptor());
        SignInTo(_currentSession);
        _harness.ConfigureServices(services => services.AddScoped(_ => failingContext));

        await _harness.Service.SignOut("refresh-token");

        await _harness
            .Cognito.Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == "refresh-token"),
                Arg.Any<CancellationToken>()
            );
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == Microsoft.Extensions.Logging.LogLevel.Error
            && e.Message.Contains("step-up token during sign-out", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task SignOut_WhenStepUpTokenDeletionHangs_ShouldTimeOutAndStillRevokeTheRefreshToken()
    {
        await using var hangingContext = Fixture.CreateContext(new HangingCommandInterceptor());
        SignInTo(_currentSession);
        _harness.ConfigureServices(services => services.AddScoped(_ => hangingContext));

        await _harness.Service.SignOut("refresh-token").WaitAsync(TimeSpan.FromSeconds(30), Ct);

        await _harness
            .Cognito.Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == "refresh-token"),
                CancellationToken.None
            );
        _harness.Logs.Entries.ShouldContain(e =>
            e.LogLevel == Microsoft.Extensions.Logging.LogLevel.Error
            && e.Message.Contains("Timed out after 5s", StringComparison.Ordinal)
        );
    }

    private sealed class HangingCommandInterceptor : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return result;
        }
    }

    private sealed class FailingCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Simulated database failure.");
    }

    private static readonly CognitoSessionId _currentSession = CognitoSessionId.Parse("session-1");

    private void SignInTo(CognitoSessionId sessionId) =>
        _harness
            .UpdateCurrentUser(x => x with { CognitoUsername = _user.CognitoUsername })
            .UpdateSessionId(sessionId);

    private async Task AddStepUpToken(int userId, CognitoSessionId sessionId)
    {
        var token = new UserStepUpToken();
        var entry = Context.Entry(token);
        entry.Property(x => x.UserId).CurrentValue = userId;
        entry.Property(x => x.TokenHash).CurrentValue = "hash";
        entry.Property(x => x.ExpiresAt).CurrentValue = _testTime.AddMinutes(5);
        entry.Property(x => x.IssuedAt).CurrentValue = _testTime;
        entry.Property(x => x.SessionId).CurrentValue = sessionId;
        await AddEntity(token, Ct);
    }

    private Task<int[]> GetStepUpTokenUserIds() =>
        _harness.GetClearedContext().UserStepUpTokens.Select(x => x.UserId).ToArrayAsync(Ct);

    [Fact]
    public async Task SignOut_ShouldDeleteTheStepUpTokenAndRevokeTheRefreshTokenWithoutCancellation()
    {
        await AddStepUpToken(_user.Id, _currentSession);
        SignInTo(_currentSession);

        await _harness.Service.SignOut("refresh-token");

        (await GetStepUpTokenUserIds()).ShouldBeEmpty();
        await _harness
            .Cognito.Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(r => r.Token == "refresh-token"),
                CancellationToken.None
            );
    }

    [Fact]
    public async Task SignOut_WhenCognitoIsThrottling_ShouldCompleteSuccessfully()
    {
        _harness
            .Cognito.Mock.RevokeTokenAsync(
                Arg.Any<RevokeTokenRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Throws(new TooManyRequestsException("Rate exceeded"));

        Exception? exception = await Record.ExceptionAsync(() =>
            _harness.Service.SignOut(_harness.Cognito.RefreshToken)
        );

        exception.ShouldBeNull();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenUserHasOneSelectableOrganisation_ShouldSelectIt()
    {
        UserOrgMembership[] memberships = await AddMemberships(
            UserOrgStatus.Active,
            UserOrgStatus.Inactive
        );

        await CompleteFullLogin();

        (await GetSelectedOrganisationIds()).ShouldBe([memberships[0].OrganisationId]);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenUserHasManySelectableOrganisations_ShouldClearTheSelection()
    {
        UserOrgMembership[] memberships = await AddMemberships(
            UserOrgStatus.Active,
            UserOrgStatus.Active
        );
        await SelectOrganisation(memberships[1]);

        await CompleteFullLogin();

        (await GetSelectedOrganisationIds()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Login_WhenAChallengeIsReturned_ShouldNotChangeTheSelection()
    {
        UserOrgMembership[] memberships = await AddMemberships(
            UserOrgStatus.Active,
            UserOrgStatus.Active
        );
        await SelectOrganisation(memberships[1]);

        await AttemptLoginAndGetChallenge();

        (await GetSelectedOrganisationIds()).ShouldBe([memberships[1].OrganisationId]);
    }

    [Fact]
    public async Task RefreshAuthenticationToken_ShouldNotChangeTheSelection()
    {
        UserOrgMembership[] memberships = await AddMemberships(
            UserOrgStatus.Active,
            UserOrgStatus.Active
        );
        AuthenticationCredentialsDto credentials = await CompleteFullLogin();
        await SelectOrganisation(memberships[1]);

        RefreshResult result = await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = credentials.RefreshToken },
            TestContext.Current.CancellationToken
        );

        result.ShouldBeSuccess();
        (await GetSelectedOrganisationIds()).ShouldBe([memberships[1].OrganisationId]);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessful_ShouldRecordLastActive()
    {
        await CompleteFullLogin();

        (await GetLastActive()).ShouldBe(_testTime);
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.Active, true)]
    [InlineData((int)UserOrgMembershipStatus.Inactive, true)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated, false)]
    [InlineData((int)UserOrgMembershipStatus.Removed, false)]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessful_ShouldRecordLastActiveOnlyForAuthorisedOrganisations(
        int membershipStatus,
        bool shouldRecord
    )
    {
        UserOrgMembership membership = await AddMembershipWithStatus(
            (UserOrgMembershipStatus)membershipStatus
        );

        await CompleteFullLogin();

        DateTime? organisationLastActive = await _harness
            .GetClearedContext()
            .Organisations.Where(x => x.Id == membership.OrganisationId)
            .Select(x => x.LastActive)
            .SingleAsync(Ct);
        organisationLastActive.ShouldBe(shouldRecord ? _testTime : null);
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.Active, (int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Inactive, (int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated, (int)UserOrgMembershipStatus.Deactivated)]
    [InlineData((int)UserOrgMembershipStatus.Removed, (int)UserOrgMembershipStatus.Removed)]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessful_ShouldMarkInactiveMembershipsAsActive(
        int membershipStatus,
        int expectedStatus
    )
    {
        UserOrgMembership membership = await AddMembershipWithStatus(
            (UserOrgMembershipStatus)membershipStatus
        );

        await CompleteFullLogin();

        (await GetMembershipStatus(membership)).ShouldBe((UserOrgMembershipStatus)expectedStatus);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeIsIncorrect_ShouldNotMarkInactiveMembershipsAsActive()
    {
        UserOrgMembership membership = await AddMembershipWithStatus(
            UserOrgMembershipStatus.Inactive
        );
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                Code = "incorrect-code",
            },
            Ct
        );

        (await GetMembershipStatus(membership)).ShouldBe(UserOrgMembershipStatus.Inactive);
    }

    [Fact]
    public async Task Login_WhenAChallengeIsReturned_ShouldNotRecordLastActive()
    {
        DateTime? before = await GetLastActive();

        await AttemptLoginAndGetChallenge();

        (await GetLastActive()).ShouldBe(before);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeIsIncorrect_ShouldNotRecordLastActive()
    {
        DateTime? before = await GetLastActive();
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                Code = "incorrect-code",
            },
            Ct
        );

        (await GetLastActive()).ShouldBe(before);
    }

    [Fact]
    public async Task RefreshAuthenticationToken_ShouldNotRecordLastActive()
    {
        AuthenticationCredentialsDto credentials = await CompleteFullLogin();
        await ClearLastActive();

        await _harness.Service.RefreshAuthenticationToken(
            new RefreshAuthenticationTokenCommand() { RefreshToken = credentials.RefreshToken },
            Ct
        );

        (await GetLastActive()).ShouldBeNull();
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_ShouldReturnSuccessResult()
    {
        await PerformForBothRealAndNonRealUser(
            async (workEmail) =>
            {
                var result = await _harness.Service.InitiateForgottenPasswordProcedure(
                    new() { Email = workEmail },
                    Ct
                );

                result.ShouldBeSuccess();
            }
        );
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_WhenTooManyAttemptsHaveOccurred_ShouldReturnTooManyAttemptsError()
    {
        _harness
            .Cognito.Mock.ForgotPasswordAsync(
                Arg.Any<ForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<LimitExceededException>();

        await PerformForBothRealAndNonRealUser(
            async (workEmail) =>
            {
                Result<InitiateForgottenPasswordProcedureError> result = await _harness
                    .UpdateCurrentTime(_testTime)
                    .Service.InitiateForgottenPasswordProcedure(new() { Email = workEmail }, Ct);
                result
                    .ShouldBeError()
                    .ShouldBeOfType<InitiateForgottenPasswordProcedureError.NumberOfAttemptsExceeded>();
            }
        );
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_WhenUserExists_ShouldSendForgotPasswordCommandToCognito()
    {
        _ = await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        _harness
            .Cognito.ResetPasswordCommands.ShouldHaveSingleItem()
            .Username.ShouldBe(_user.CognitoUsername.Value);
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_WhenUserDoesNotExist_ShouldSendForgotPasswordCommandToCognito()
    {
        _ = await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = "notreal@email.com" },
            Ct
        );

        _harness.Cognito.ResetPasswordCommands.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_WhenCognitoRejectsADisabledUser_ShouldReturnSuccess()
    {
        _harness
            .Cognito.Mock.ForgotPasswordAsync(
                Arg.Any<ForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new NotAuthorizedException("User is disabled."));

        Result<InitiateForgottenPasswordProcedureError> result =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task InitiateForgottenPasswordFlow_WhenCognitoHasNoVerifiedEmailForTheUser_ShouldReturnSuccess()
    {
        _harness
            .Cognito.Mock.ForgotPasswordAsync(
                Arg.Any<ForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(
                new InvalidParameterException(
                    "Cannot reset password for the user as there is no registered/verified email or phone_number"
                )
            );

        Result<InitiateForgottenPasswordProcedureError> result =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );

        result.ShouldBeSuccess();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCognitoRejectsADisabledUser_ShouldReturnCodeMismatchError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new NotAuthorizedException("User is disabled."));

        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.CodeMismatch>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenAResetRequestHasBeenInitiated_ShouldReturnSuccess()
    {
        Result<InitiateForgottenPasswordProcedureError> initiateResult =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );
        initiateResult.ShouldBeSuccess();

        var updatedPassword = "new-password";
        var result = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                NewPassword = updatedPassword,
            }
        );
        result.ShouldBeSuccess();

        var resetCommand = _harness.Cognito.ResetPasswordCommands.ShouldHaveSingleItem();
        resetCommand.ShouldBe(
            new MockAmazonCognitoIdentityProvider.ResetPasswordCommand()
            {
                Username = _user.CognitoUsername.Value,
                UpdatedPassword = updatedPassword,
            }
        );
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenAResetRequestHasBeenInitiatedAndUserExist_ShouldSendSecurityNotification()
    {
        Result<InitiateForgottenPasswordProcedureError> initiateResult =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );
        initiateResult.ShouldBeSuccess();

        var updatedPassword = "new-password";
        var result = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                NewPassword = updatedPassword,
            }
        );
        result.ShouldBeSuccess();

        _harness
            .Emails.Sent.ShouldHaveSingleItem()
            .ShouldBeOfType<SecurityNotificationEmail>()
            .ChangedValue.ShouldBe(ChangedUserData.Password);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenSuccessful_ShouldDeleteThePasswordSignInAttempts()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "previous-session",
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "previous-session");
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        (await _harness.GetPasswordSignInAttempts(_user.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenPasswordUpdateFails_ShouldNotDeleteThePasswordSignInAttempts()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "previous-session",
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "previous-session");
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        _ = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                NewPassword = _harness.Cognito.InvalidPassword,
            }
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .CompletedSignInAfter(null)
            .ShouldBeTrue();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenAResetRequestHasBeenInitiatedAndUserExistButPasswordUpdateFails_ShouldNotSendSecurityNotification()
    {
        Result<InitiateForgottenPasswordProcedureError> initiateResult =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );
        initiateResult.ShouldBeSuccess();

        _ = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                NewPassword = _harness.Cognito.InvalidPassword,
            }
        );

        _harness.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenIncorrectConfirmationCodeIsProvided_ShouldReturnCodeMismatchError()
    {
        Result<InitiateForgottenPasswordProcedureError> initiateResult =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );
        initiateResult.ShouldBeSuccess();

        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                ConfirmationCode = "invalid-code",
            }
        );

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.CodeMismatch>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenInvalidPasswordIsProvided_ShouldReturnInvalidPassword()
    {
        Result<InitiateForgottenPasswordProcedureError> initiateResult =
            await _harness.Service.InitiateForgottenPasswordProcedure(
                new() { Email = _user.WorkEmail },
                Ct
            );
        initiateResult.ShouldBeSuccess();

        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest(x =>
            x with
            {
                NewPassword = _harness.Cognito.InvalidPassword,
            }
        );

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.InvalidPassword>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCognitoThrowsRequestLimitExceededException_ShouldReturnTooManyRequestsError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<LimitExceededException>();
        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.TooManyRequests>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCognitoThrowsTooManyRequestsExceptionException_ShouldReturnTooManyRequestsError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<TooManyRequestsException>();
        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.TooManyRequests>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCognitoThrowsTooManyFailedAttemptsException_ShouldReturnTooManyFailedAttemptsError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<TooManyFailedAttemptsException>();
        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.TooManyFailedAttempts>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCodeExpires_ShouldReturnCodeExpiredError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<ExpiredCodeException>();
        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.CodeExpired>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenHistoryPolicyViolated_ShouldReturnHistoryPolicyViolationError()
    {
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync<PasswordHistoryPolicyViolationException>();
        Result<ConfirmNewPasswordError> result = await MakeValidConfirmPasswordRequest();

        result.ShouldBeError().ShouldBeOfType<ConfirmNewPasswordError.HistoryPolicyViolation>();
    }

    [Fact]
    public async Task Login_WhenAnMfaChallengeIsReturned_ShouldTrackThePasswordCheckForThatSession()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.SessionHash.ShouldBe(PasswordSignInAttempt.Hash(challenge.AuthenticationSession));
        session.PasswordCheckPassedAt.ShouldBe(_testTime);
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task Login_WhenMfaIsNotSetUp_ShouldTrackThePasswordCheckForTheSetupSession()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        challenge.ChallengeType.ShouldBe(UkpsChallengeType.MultiFactorAuthenticationSetupRequired);
        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .SessionHash.ShouldBe(PasswordSignInAttempt.Hash(challenge.AuthenticationSession));
    }

    [Fact]
    public async Task Login_WhenPasswordIsIncorrect_ShouldNotTrackAPasswordCheck()
    {
        await _harness.Service.Login(
            _defaultLoginRequest with
            {
                Password = _harness.Cognito.InvalidPassword,
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task Login_WhenAPreviousSignInWasCompleted_ShouldNotStartANewSession()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "previous-session",
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "previous-session");

        _ = await AttemptLoginAndGetChallenge();

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempts(_user.Id)
        ).ShouldHaveSingleItem();
        session.SessionHash.ShouldBe(PasswordSignInAttempt.Hash("previous-session"));
        session.CompletedSignInAfter(null).ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessful_ShouldTrackMfaCompleted()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");

        await CompleteFullLogin();

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBe(_testTime);
        session.CompletedSignInAfter(null).ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenCodeIsIncorrect_ShouldNotTrackMfaCompleted()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
                Code = "incorrect-code",
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSessionDiffersFromThePasswordCheck_ShouldSucceedWithoutTrackingMfaCompleted()
    {
        _harness.Cognito.SetPhoneNumber(_user.CognitoUsername, "+447700900123");
        await AttemptLoginAndGetChallenge();

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = _harness.Cognito.ValidAuthenticationSession,
            },
            Ct
        );

        result.ShouldBeSuccess();
        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSuccessful_ShouldTrackMfaCompleted()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result =
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            );

        result.ShouldBeSuccess();
        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBe(_testTime);
        session.CompletedSignInAfter(null).ShouldBeTrue();
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenCodeIsIncorrect_ShouldNotTrackMfaCompleted()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
            CreateSetupCommand(challenge) with
            {
                Code = "incorrect-code",
            },
            Ct
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    private Task<Result<ConfirmNewPasswordError>> MakeValidConfirmPasswordRequest(
        Func<ConfirmNewPasswordCommand, ConfirmNewPasswordCommand>? overrides = null
    )
    {
        var defaultCommand = new ConfirmNewPasswordCommand()
        {
            Email = _user.WorkEmail,
            ConfirmationCode = _harness.Cognito.ValidForgotPasswordCode,
            NewPassword = "new-password",
        };
        var command = overrides is null ? defaultCommand : overrides(defaultCommand);
        return _harness.Service.ConfirmNewPassword(command, Ct);
    }

    private async Task PerformForBothRealAndNonRealUser(Func<string, Task> task)
    {
        string[] cases = [_user.WorkEmail, "non-existent-user@email.com"];

        foreach (var workEmail in cases)
        {
            await task(workEmail);
        }
    }

    private async Task<UserOrgMembership[]> AddMemberships(
        params UserOrgStatus[] organisationStatuses
    )
    {
        UserOrgMembership[] memberships = organisationStatuses
            .Select(status =>
                new UserOrgMembershipFaker()
                    .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.Active)
                    .Generate()
                    .Update(x =>
                    {
                        x.UserId = _user.Id;
                        x.Organisation = new OrganisationFaker()
                            .Generate()
                            .Update(o => o.Status = status);
                    })
            )
            .ToArray();

        await AddEntities(memberships, TestContext.Current.CancellationToken);
        return memberships;
    }

    private RespondToMultiFactorAuthenticationSetupChallengeCommand CreateSetupCommand(
        InitiateAuthenticationError.Challenge challenge
    ) =>
        new()
        {
            Username = _user.WorkEmail,
            Code = _harness.Cognito.ValidMfaCode,
            AuthenticationSession = challenge.AuthenticationSession,
        };

    private async Task AddMembershipForMfaSetup(bool isReset)
    {
        if (isReset)
        {
            await AddMemberships(UserOrgStatus.Active);
            await _harness.GetClearedContext().MarkMfaResetPending(_user.Id, Ct);
        }
        else
        {
            await AddMembershipAwaitingSetup();
        }
    }

    private async Task<UserOrgMembership> AddMembershipAwaitingSetup()
    {
        UserOrgMembership membership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => UserOrgMembershipStatus.AwaitingSetup)
            .Generate()
            .Update(x =>
            {
                x.UserId = _user.Id;
                x.Organisation = new OrganisationFaker()
                    .Generate()
                    .Update(o => o.Status = UserOrgStatus.Active);
            });

        await AddEntities([membership], Ct);
        return membership;
    }

    private async Task SelectOrganisation(UserOrgMembership membership)
    {
        await Context
            .UserOrgMemberships.Where(x => x.Id == membership.Id)
            .ExecuteUpdateAsync(
                x => x.SetProperty(m => m.IsSelectedAsCurrentOrganisation, true),
                TestContext.Current.CancellationToken
            );
    }

    private Task<int[]> GetSelectedOrganisationIds() =>
        _harness
            .GetClearedContext()
            .UserOrgMemberships.Where(x =>
                x.UserId == _user.Id && x.IsSelectedAsCurrentOrganisation
            )
            .Select(x => x.OrganisationId)
            .ToArrayAsync(TestContext.Current.CancellationToken);

    private async Task ClearLastActive()
    {
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.LastActive, (DateTime?)null), Ct);
    }

    private async Task<UserOrgMembership> AddMembershipWithStatus(UserOrgMembershipStatus status)
    {
        UserOrgMembership membership = new UserOrgMembershipFaker()
            .RuleFor(x => x.Status, _ => status)
            .Generate()
            .Update(x =>
            {
                x.UserId = _user.Id;
                x.Organisation = new OrganisationFaker()
                    .Generate()
                    .Update(o => o.LastActive = null);
            });
        return await AddEntity(membership, Ct);
    }

    private Task<UserOrgMembershipStatus> GetMembershipStatus(UserOrgMembership membership) =>
        _harness
            .GetClearedContext()
            .UserOrgMemberships.Where(x => x.Id == membership.Id)
            .Select(x => x.Status)
            .SingleAsync(Ct);

    private Task<DateTime?> GetLastActive() =>
        _harness
            .GetClearedContext()
            .Users.Where(x => x.Id == _user.Id)
            .Select(x => x.LastActive)
            .SingleAsync(Ct);

    private void RequireMfaTypeSelection(params string[] mfasCanChoose) =>
        _harness.Cognito.RequireMfaTypeSelection(_user.CognitoUsername, mfasCanChoose);

    private Task<AdminRespondToAuthChallengeResponse> ShouldHaveAnsweredSelectMfaTypeWith(
        string answer
    ) =>
        _harness
            .Cognito.Mock.Received(1)
            .AdminRespondToAuthChallengeAsync(
                Arg.Is<AdminRespondToAuthChallengeRequest>(r =>
                    r.ChallengeName == ChallengeNameType.SELECT_MFA_TYPE
                    && r.ChallengeResponses["ANSWER"] == answer
                ),
                Arg.Any<CancellationToken>()
            );

    private FailingDbContextFactory UseFailingTrackerDatabase()
    {
        var factory = new FailingDbContextFactory();
        _harness.ConfigureServices(services =>
            services.AddSingleton<IDbContextFactory<AppDbContext>>(factory)
        );
        return factory;
    }

    private async Task<InitiateAuthenticationError.Challenge> AttemptLoginAndGetChallenge(
        LoginRequest? overrideLogin = null
    )
    {
        LoginResult loginResult = await _harness.Service.Login(
            overrideLogin ?? _defaultLoginRequest,
            TestContext.Current.CancellationToken
        );
        InitiateAuthenticationError.Challenge challenge = loginResult
            .ShouldBeError()
            .ShouldBeOfType<InitiateAuthenticationError.Challenge>();
        return challenge;
    }

    private async Task AssertEmailMarkedAsVerified() =>
        await _harness
            .Cognito.Mock.Received(1)
            .AdminUpdateUserAttributesAsync(
                Arg.Is<AdminUpdateUserAttributesRequest>(x =>
                    x.UserAttributes.Any(a =>
                        string.Equals(a.Name, "email_verified", StringComparison.Ordinal)
                    )
                ),
                Arg.Any<CancellationToken>()
            );

    private async Task AssertEmailNotMarkedAsVerified() =>
        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminUpdateUserAttributesAsync(
                Arg.Any<AdminUpdateUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            );

    private async Task<AuthenticationCredentialsDto> CompleteFullLogin()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        LoginResult result = await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
            },
            TestContext.Current.CancellationToken
        );
        AuthenticationCredentialsDto loginResult = result.ShouldBeSuccess();
        return loginResult;
    }

    /// <summary>
    /// Email changes need an active membership, which the default test user does not have.
    /// </summary>
    private async Task RequestEmailChange(string newEmail, DateTime dateTime)
    {
        Organisation organisation = await AddEntity(new OrganisationFaker().Generate(), Ct);
        var context = _harness.GetClearedContext();
        User user = await context
            .Users.Include(x => x.UserOrgMemberships)
            .FirstAsync(x => x.Id == _user.Id, Ct);
        user.TryAddMembership(organisation.Id, _user.Id, dateTime).ShouldBeTrue();
        user.UpdateEmail(newEmail, "verification-code", dateTime).ShouldBeSuccess();
        await context.SaveChangesAsync(Ct);
    }

    private async Task ShouldHaveNoMfaUpdatedAudits() =>
        (
            await _harness
                .GetClearedContext()
                .UserAudits.AnyAsync(x => x.EventType == IamEventType.MfaUpdated, Ct)
        ).ShouldBeFalse();
}
