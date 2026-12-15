using System.Net;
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
using UKPS.Api.Tests.Utilities.Interceptors;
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

        await _harness.Service.SignOut(
            credentials.RefreshToken,
            TestContext.Current.CancellationToken
        );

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
            _harness.Service.SignOut("invalid-token", TestContext.Current.CancellationToken)
        );

        exception.ShouldBeNull();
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
            _harness.Service.SignOut(
                _harness.Cognito.RefreshToken,
                TestContext.Current.CancellationToken
            )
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

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenSuccessful_ShouldRecordSignInWithCurrentPassword()
    {
        await CompleteFullLogin();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.SignedIn);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPasswordEnteredTwice_ShouldRecordSignInForEitherSession(
        int completedIndex
    )
    {
        InitiateAuthenticationError.Challenge[] challenges =
        [
            await AttemptLoginAndGetChallenge(),
            await AttemptLoginAndGetChallenge(),
        ];

        (
            await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
                _defaultResponseToMfaCommand with
                {
                    AuthenticationSession = challenges[completedIndex].AuthenticationSession,
                },
                Ct
            )
        ).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.SignedIn);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPasswordResetDuringPasswordCheck_ShouldNotRecordSignInWithCurrentPassword()
    {
        _harness
            .Cognito.Mock.When(x =>
                x.AdminInitiateAuthAsync(
                    Arg.Any<AdminInitiateAuthRequest>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(_ =>
            {
                using AppDbContext otherContext = Fixture.CreateContext();
                User user = otherContext.Users.Single(x => x.Id == _user.Id);
                user.RecordPasswordChanged(_testTime);
                otherContext.SaveChanges();
            });

        await CompleteFullLogin();

        (await GetPasswordSessionHashes()).ShouldHaveSingleItem();
        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task RecordPasswordSession_FromContextsThatLoadedSameUser_ShouldKeepBoth()
    {
        await using AppDbContext first = Fixture.CreateContext();
        await using AppDbContext second = Fixture.CreateContext();
        User firstUser = await first.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        User secondUser = await second.Users.SingleAsync(x => x.Id == _user.Id, Ct);

        await first.RecordPasswordSession(firstUser, "session-a", _testTime, Ct);
        await second.RecordPasswordSession(secondUser, "session-b", _testTime, Ct);

        (await GetPasswordSessionHashes()).ShouldBe(
            [UserPasswordSession.Hash("session-a"), UserPasswordSession.Hash("session-b")],
            ignoreOrder: true
        );
    }

    [Fact]
    public async Task RecordPasswordSession_WhenPasswordChangedSinceUserLoaded_ShouldNotCountAsCurrent()
    {
        await using AppDbContext staleContext = Fixture.CreateContext();
        User staleUser = await staleContext.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        await using AppDbContext context = Fixture.CreateContext();
        Guid changeId = await context.BeginPasswordChange(_user.Id, _testTime, Ct);
        await context.RecordPasswordChanged(_user.Id, changeId, _testTime, Ct);

        await staleContext.RecordPasswordSession(staleUser, "old-session", _testTime, Ct);

        User user = await context.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        (await GetPasswordSessionHashes()).ShouldHaveSingleItem();
        await context.MarkSignedInIfCurrentPasswordSession(user, "old-session", Ct);
        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task RecordPasswordSession_WhenOlderSessionsExpired_ShouldDeleteThem()
    {
        await using AppDbContext context = Fixture.CreateContext();
        User user = await context.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        await context.RecordPasswordSession(user, "expired", _testTime.AddMinutes(-61), Ct);
        await context.RecordPasswordSession(user, "recent", _testTime.AddMinutes(-10), Ct);

        await context.RecordPasswordSession(user, "new", _testTime, Ct);

        (await GetPasswordSessionHashes()).ShouldBe(
            [UserPasswordSession.Hash("recent"), UserPasswordSession.Hash("new")],
            ignoreOrder: true
        );
    }

    [Fact]
    public async Task Login_WhenMfaChallenged_ShouldRecordPasswordSession()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
        (await GetPasswordSessionHashes()).ShouldBe([
            UserPasswordSession.Hash(challenge.AuthenticationSession),
        ]);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPasswordResetSincePasswordEntered_ShouldNotRecordSignInWithCurrentPassword()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );
        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        (
            await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
                _defaultResponseToMfaCommand with
                {
                    AuthenticationSession = challenge.AuthenticationSession,
                },
                Ct
            )
        ).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenSuccessful_ShouldClearSignInWithCurrentPassword()
    {
        await CompleteFullLogin();
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenPasswordUpdateFails_ShouldKeepSignInWithCurrentPassword()
    {
        await CompleteFullLogin();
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

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.SignedIn);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationChallenge_WithSessionFromBeforePasswordReset_ShouldNotRecordSignInWithCurrentPassword()
    {
        InitiateAuthenticationError.Challenge oldPasswordChallenge =
            await AttemptLoginAndGetChallenge();
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );
        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();
        _ = await AttemptLoginAndGetChallenge(
            _defaultLoginRequest with
            {
                Password = "new-password",
            }
        );

        (
            await _harness.Service.RespondToMultiFactorAuthenticationChallenge(
                _defaultResponseToMfaCommand with
                {
                    AuthenticationSession = oldPasswordChallenge.AuthenticationSession,
                },
                Ct
            )
        ).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task RespondToMultiFactorAuthenticationSetupChallenge_WhenSuccessful_ShouldRecordSignInWithCurrentPassword()
    {
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();

        (
            await _harness.Service.RespondToMultiFactorAuthenticationSetupChallenge(
                CreateSetupCommand(challenge),
                Ct
            )
        ).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.SignedIn);
    }

    [Fact]
    public async Task Login_WhenRecordingPasswordVerifiedFails_ShouldStillReturnChallenge()
    {
        await using AppDbContext failingContext = Fixture.CreateContext(
            new FailingNonQueryInterceptor()
        );
        _harness.ConfigureServices(services => services.AddScoped(_ => failingContext));

        _ = await AttemptLoginAndGetChallenge();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenSignedInSinceUserLoaded_ShouldClearIt()
    {
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );
        _harness
            .Cognito.Mock.When(x =>
                x.ConfirmForgotPasswordAsync(
                    Arg.Any<ConfirmForgotPasswordRequest>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(_ =>
            {
                using AppDbContext otherContext = Fixture.CreateContext();
                User user = otherContext.Users.Single(x => x.Id == _user.Id);
                user.RecordSignedInWithCurrentPassword();
                otherContext.SaveChanges();
            });

        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        (await GetPasswordSignInState()).ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenSaveFails_ShouldStillSendSecurityEmail()
    {
        await using AppDbContext failingContext = Fixture.CreateContext(
            new FailingNonQueryInterceptor(succeedFirst: 1)
        );
        _harness.ConfigureServices(services => services.AddScoped(_ => failingContext));
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        _harness.Emails.Sent.ShouldHaveSingleItem().ShouldBeOfType<SecurityNotificationEmail>();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenPendingChangeCannotBeRecorded_ShouldNotChangePassword()
    {
        await using AppDbContext failingContext = Fixture.CreateContext(
            new FailingNonQueryInterceptor()
        );
        _harness.ConfigureServices(services => services.AddScoped(_ => failingContext));

        await Should.ThrowAsync<DbUpdateException>(() => MakeValidConfirmPasswordRequest());

        await _harness
            .Cognito.Mock.DidNotReceive()
            .ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenSaveFails_ShouldNotCountAsSignedInUntilNewPasswordIsUsed()
    {
        await CompleteFullLogin();
        RequireMfaAgain();
        InitiateAuthenticationError.Challenge oldPasswordChallenge =
            await AttemptLoginAndGetChallenge();
        await ResetPasswordWithFailedSave();
        (await HasSignedInWithCurrentPassword()).ShouldBeFalse();

        (await CompleteMfa(oldPasswordChallenge)).ShouldBeSuccess();
        (await HasSignedInWithCurrentPassword()).ShouldBeFalse();

        _harness.UpdateCurrentTime(_testTime.AddMinutes(11));
        RequireMfaAgain();
        InitiateAuthenticationError.Challenge newPasswordChallenge =
            await AttemptLoginAndGetChallenge(
                _defaultLoginRequest with
                {
                    Password = "new-password",
                }
            );
        (await CompleteMfa(newPasswordChallenge)).ShouldBeSuccess();

        (await HasSignedInWithCurrentPassword()).ShouldBeTrue();
        (await GetPendingPasswordChangeCount()).ShouldBe(0);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenRejected_ShouldDiscardPendingChange()
    {
        await CompleteFullLogin();

        (
            await MakeValidConfirmPasswordRequest(x => x with { ConfirmationCode = "wrong" })
        ).ShouldBeError();

        (await GetPendingPasswordChangeCount()).ShouldBe(0);
        (await HasSignedInWithCurrentPassword()).ShouldBeTrue();
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenCognitoRejectsRequestAsInvalid_ShouldDiscardPendingChange()
    {
        MockConfirmForgotPasswordFailure(
            new InvalidParameterException("invalid") { StatusCode = HttpStatusCode.BadRequest }
        );

        await Should.ThrowAsync<InvalidParameterException>(() => MakeValidConfirmPasswordRequest());

        (await GetPendingPasswordChangeCount()).ShouldBe(0);
    }

    [Fact]
    public async Task ConfirmNewPassword_WhenOutcomeUnknown_ShouldKeepPendingChange()
    {
        await CompleteFullLogin();
        MockConfirmForgotPasswordFailure(new HttpRequestException("connection lost"));

        await Should.ThrowAsync<HttpRequestException>(() => MakeValidConfirmPasswordRequest());

        (await GetPendingPasswordChangeCount()).ShouldBe(1);
        (await HasSignedInWithCurrentPassword()).ShouldBeFalse();
    }

    // The new password is accepted while the change is still waiting to be recorded.
    [Theory]
    [InlineData(1, true)]
    [InlineData(-1, false)]
    public async Task RespondToMultiFactorAuthenticationChallenge_WhenPasswordCheckedBeforeChangeRecorded_ShouldCountOnlyIfCheckedAfterChange(
        int checkOffsetSeconds,
        bool expected
    )
    {
        await CompleteFullLogin();
        RequireMfaAgain();
        await using AppDbContext changeContext = Fixture.CreateContext();
        Guid changeId = await changeContext.BeginPasswordChange(
            _user.Id,
            _testTime.AddSeconds(-2),
            Ct
        );
        _harness.UpdateCurrentTime(_testTime.AddSeconds(checkOffsetSeconds));
        InitiateAuthenticationError.Challenge challenge = await AttemptLoginAndGetChallenge();
        await changeContext.RecordPasswordChanged(_user.Id, changeId, _testTime, Ct);
        _harness.GetClearedContext();

        (await CompleteMfa(challenge)).ShouldBeSuccess();

        (await HasSignedInWithCurrentPassword()).ShouldBe(expected);
    }

    private async Task ResetPasswordWithFailedSave()
    {
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );
        _harness
            .Cognito.Mock.When(x =>
                x.ConfirmForgotPasswordAsync(
                    Arg.Any<ConfirmForgotPasswordRequest>(),
                    Arg.Any<CancellationToken>()
                )
            )
            .Do(_ => Context.Database.ExecuteSqlRaw(BlockPasswordVersionUpdates));
        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();
        await Context.Database.ExecuteSqlRawAsync(AllowPasswordVersionUpdates, Ct);
        _harness.GetClearedContext();
    }

    private const string BlockPasswordVersionUpdates =
        "ALTER TABLE ukps.app_user ADD CONSTRAINT test_block_version CHECK (password_version = 0) NOT VALID";

    private const string AllowPasswordVersionUpdates =
        "ALTER TABLE ukps.app_user DROP CONSTRAINT test_block_version";

    // The mock stops challenging a user who has completed MFA.
    private void RequireMfaAgain() =>
        _harness.Cognito.SetSoftwareTokenMfa(_user.CognitoUsername.Value, enabled: false);

    private void MockConfirmForgotPasswordFailure(Exception exception) =>
        _harness
            .Cognito.Mock.ConfirmForgotPasswordAsync(
                Arg.Any<ConfirmForgotPasswordRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(exception);

    private Task<LoginResult> CompleteMfa(InitiateAuthenticationError.Challenge challenge) =>
        _harness.Service.RespondToMultiFactorAuthenticationChallenge(
            _defaultResponseToMfaCommand with
            {
                AuthenticationSession = challenge.AuthenticationSession,
            },
            Ct
        );

    private Task<bool> HasSignedInWithCurrentPassword() =>
        _harness.GetClearedContext().HasSignedInWithCurrentPassword(_user.Id, Ct);

    private Task<int> GetPendingPasswordChangeCount() =>
        _harness
            .GetClearedContext()
            .UserPendingPasswordChanges.CountAsync(x => x.UserId == _user.Id, Ct);

    [Fact]
    public async Task ConfirmNewPassword_WhenRecordingFailsTransiently_ShouldRetryAndClearSignIn()
    {
        await CompleteFullLogin();
        var interceptor = new TransientNonQueryFailureInterceptor(failOnAttempt: 2);
        await using AppDbContext failingContext = Fixture.CreateContext(interceptor);
        _harness.ConfigureServices(services => services.AddScoped(_ => failingContext));
        await _harness.Service.InitiateForgottenPasswordProcedure(
            new() { Email = _user.WorkEmail },
            Ct
        );

        (await MakeValidConfirmPasswordRequest()).ShouldBeSuccess();

        interceptor.Attempts.ShouldBe(4);
        await using AppDbContext context = Fixture.CreateContext();
        User user = await context.Users.SingleAsync(x => x.Id == _user.Id, Ct);
        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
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

    private Task<string[]> GetPasswordSessionHashes() =>
        _harness
            .GetClearedContext()
            .UserPasswordSessions.Where(x => x.UserId == _user.Id)
            .Select(x => x.SessionHash)
            .ToArrayAsync(Ct);

    private Task<PasswordSignInState> GetPasswordSignInState() =>
        _harness
            .GetClearedContext()
            .Users.Where(x => x.Id == _user.Id)
            .Select(x => x.PasswordSignInState)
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
