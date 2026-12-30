using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.Errors;
using UKPS.Api.Application.Common;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Persistence;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class MfaRecoveryServiceTests : DatabaseTestBase
{
    private const string Session = "authentication-session";
    private const string LinkPrefix = "https://example.com/reset-mfa?token=";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DateTime _testTime = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private readonly ServiceTestHarness<MfaRecoveryService> _harness;

    public MfaRecoveryServiceTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = CreateHarness(Context);
    }

    private ServiceTestHarness<MfaRecoveryService> CreateHarness(
        AppDbContext context,
        int minimumDurationMilliseconds = 0
    )
    {
        IMfaResetLinkCreator linkCreator = Substitute.For<IMfaResetLinkCreator>();
        linkCreator
            .GetMfaResetLink(Arg.Any<string>())
            .Returns(x => new Uri(LinkPrefix + x.Arg<string>()));
        var harness = new ServiceTestHarness<MfaRecoveryService>(context);
        harness
            .UpdateCurrentTime(_testTime)
            .ConfigureServices(x =>
                x.AddScoped<MfaRecoveryService>()
                    .AddSingleton(_ => linkCreator)
                    .Configure<AccountRecoveryOptions>(options =>
                        options.MfaResetMinimumDurationMilliseconds = minimumDurationMilliseconds
                    )
                    .AddSingleton(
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
        return harness;
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.Active)]
    [InlineData((int)UserOrgMembershipStatus.Inactive)]
    public async Task RequestMfaReset_WhenEligible_ShouldEmailALinkAndStoreOnlyTheTokenHash(
        int status
    )
    {
        User user = await AddUser((UserOrgMembershipStatus)status);
        await SignIn(user);

        await Request(user.WorkEmail.ToUpper(CultureInfo.InvariantCulture));

        SendEmailCommand command = _harness.Emails.SentCommands.ShouldHaveSingleItem();
        command.RecipientAddress.ShouldBe(user.WorkEmail);
        command.PersonIdentifier.ShouldBe(user.CognitoUsername);
        command
            .Email.ShouldBeOfType<MfaResetRequestEmail>()
            .ExpiryTimespan.ShouldBe(TimeSpan.FromMinutes(30));
        string token = SentTokens().ShouldHaveSingleItem();
        UserMfaResetToken stored = (await GetTokens()).ShouldHaveSingleItem();
        stored.UserId.ShouldBe(user.Id);
        stored.TokenHash.ShouldNotBe(token);
        stored.TokenHash.ShouldBe(UserMfaResetToken.Hash(token));
        stored.IssuedAt.ShouldBe(_testTime);
        stored.ExpiresAt.ShouldBe(_testTime.AddMinutes(30));
    }

    [Fact]
    public async Task RequestMfaReset_WhenEmailIsUnknown_ShouldDoNothing()
    {
        await Request("unknown@example.com");

        await ShouldHaveDoneNothing();
    }

    [Fact]
    public async Task RequestMfaReset_WhenUserNeverSignedIn_ShouldDoNothing()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);

        await Request(user.WorkEmail);

        await ShouldHaveDoneNothing();
    }

    [Fact]
    public async Task RequestMfaReset_WhenOnlyThePasswordWasChecked_ShouldDoNothing()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await _harness.PasswordSignIns.TrackPasswordChecked(user.Id, Session, _testTime);

        await Request(user.WorkEmail);

        await ShouldHaveDoneNothing();
    }

    [Fact]
    public async Task RequestMfaReset_WhenPasswordChangedSinceSignIn_ShouldDoNothing()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);
        await _harness.PasswordSignIns.TrackPasswordChanged(user.Id, _testTime.AddMinutes(1));

        await Request(user.WorkEmail);

        await ShouldHaveDoneNothing();
    }

    [Theory]
    [InlineData((int)UserOrgMembershipStatus.AwaitingSetup)]
    [InlineData((int)UserOrgMembershipStatus.Deactivated)]
    [InlineData((int)UserOrgMembershipStatus.Removed)]
    public async Task RequestMfaReset_WhenNoMembershipIsEnabled_ShouldDoNothing(int status)
    {
        User user = await AddUser((UserOrgMembershipStatus)status);
        await SignIn(user);

        await Request(user.WorkEmail);

        await ShouldHaveDoneNothing();
    }

    [Fact]
    public async Task RequestMfaReset_WhenDeactivatedInOnlyOneOrganisation_ShouldSendTheEmail()
    {
        User user = await AddUser(
            UserOrgMembershipStatus.Deactivated,
            UserOrgMembershipStatus.Active
        );
        await SignIn(user);

        await Request(user.WorkEmail);

        _harness.Emails.Sent.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RequestMfaReset_WhenRepeated_ShouldSendANewLinkAndReplaceTheOldToken()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);

        await Request(user.WorkEmail);
        DateTime later = _testTime.AddSeconds(1);
        _harness.UpdateCurrentTime(later);
        await Request(user.WorkEmail);

        List<string> tokens = SentTokens();
        tokens.Count.ShouldBe(2);
        tokens.ShouldBeUnique();
        UserMfaResetToken stored = (await GetTokens()).ShouldHaveSingleItem();
        stored.TokenHash.ShouldBe(UserMfaResetToken.Hash(tokens[1]));
        stored.IssuedAt.ShouldBe(later);
        stored.ExpiresAt.ShouldBe(later.AddMinutes(30));
    }

    [Fact]
    public async Task RequestMfaReset_WhenTheEmailCannotBeSent_ShouldLogWithoutThrowing()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Email service unavailable"));

        await Should.NotThrowAsync(() => Request(user.WorkEmail));

        LogEntry log = _harness
            .Logs.Entries.Where(x => x.LogLevel == LogLevel.Error)
            .ShouldHaveSingleItem();
        log.Message.ShouldContain($"user {user.Id}");
        log.Message.ShouldNotContain(user.WorkEmail);
    }

    [Fact]
    public async Task RequestMfaReset_WhenTheTokenCannotBeIssued_ShouldLogWithoutThrowing()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);
        await using AppDbContext context = Fixture.CreateContext(new FailingTokenInterceptor());
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(context);

        await Should.NotThrowAsync(() =>
            harness.Service.RequestMfaReset(new() { Email = user.WorkEmail }, Ct)
        );

        harness.Emails.Sent.ShouldBeEmpty();
        (await GetTokens()).ShouldBeEmpty();
        LogEntry log = harness
            .Logs.Entries.Where(x =>
                x.Message.Contains("MFA reset token", StringComparison.Ordinal)
            )
            .ShouldHaveSingleItem();
        log.LogLevel.ShouldBe(LogLevel.Error);
        log.Message.ShouldContain($"user {user.Id}");
        log.Message.ShouldNotContain(user.WorkEmail);
    }

    [Fact]
    public async Task RequestMfaReset_WhenTheEmailChangesDuringTheRequest_ShouldNotSendALink()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);
        await using AppDbContext context = Fixture.CreateContext(
            new BeforeCommandInterceptor(
                "INSERT INTO ukps.user_mfa_reset_token",
                () => ChangeEmail(Context, user)
            )
        );
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(context);

        await harness.Service.RequestMfaReset(new() { Email = user.WorkEmail }, Ct);

        harness.Emails.Sent.ShouldBeEmpty();
        (await GetTokens()).ShouldBeEmpty();
    }

    [Fact]
    public async Task RequestMfaReset_WhenAnEmailChangeIsUncommitted_ShouldWaitAndNotSendALink()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        await SignIn(user);
        await using AppDbContext changeContext = Fixture.CreateContext();
        await using IDbContextTransaction transaction =
            await changeContext.Database.BeginTransactionAsync(Ct);
        await ChangeEmail(changeContext, user);

        Task request = Request(user.WorkEmail);
        Task firstToFinish = await Task.WhenAny(request, Task.Delay(500, Ct));
        firstToFinish.ShouldNotBe(request);
        await transaction.CommitAsync(Ct);
        await request;

        await ShouldHaveDoneNothing();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RequestMfaReset_ShouldTakeAtLeastTheMinimumDuration(bool isEligible)
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        if (isEligible)
        {
            await SignIn(user);
        }
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(
            Context,
            minimumDurationMilliseconds: 1_000
        );
        MfaRecoveryService service = harness.Service;

        long start = Stopwatch.GetTimestamp();
        await service.RequestMfaReset(new() { Email = user.WorkEmail }, Ct);

        // Timers may fire slightly early.
        Stopwatch.GetElapsedTime(start).ShouldBeGreaterThan(TimeSpan.FromMilliseconds(950));
        harness.Emails.Sent.Count.ShouldBe(isEligible ? 1 : 0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CompleteMfaReset_WhenValid_ShouldResetMfaAuditAndNotify(bool usesSms)
    {
        (User user, string token) = await AddUserWithLink();
        if (usesSms)
        {
            _harness.Cognito.SetPhoneNumber(user.CognitoUsername, "+447700900123");
        }
        else
        {
            _harness.Cognito.SetSoftwareTokenMfa(user.CognitoUsername.Value, enabled: true);
        }

        Result<CompleteMfaResetError> result = await Complete(token);

        result.IsOk.ShouldBeTrue();
        (await GetTokens()).ShouldBeEmpty();
        (await GetUser(user.Id)).TokensValidAfter.ShouldBe(_testTime);
        _harness.Cognito.HasPhoneNumber(user.CognitoUsername).ShouldBeFalse();
        _harness.Cognito.GetUser(user.CognitoUsername)!.MfaSetup.ShouldBeFalse();
        _harness.Cognito.GloballySignedOutUsers.ShouldBe([user.CognitoUsername.Value]);
        UserAudit audit = (await GetResetAudits()).ShouldHaveSingleItem();
        audit.UserId.ShouldBe(user.Id);
        audit.UpdatedBy.ShouldBe(user.Id);
        audit.UpdatedAt.ShouldBe(_testTime);
        SendEmailCommand email = _harness.Emails.SentCommands.Last();
        email.Email.ShouldBeOfType<MfaResetCompletedEmail>();
        email.RecipientAddress.ShouldBe(user.WorkEmail);
        email.PersonIdentifier.ShouldBe(user.CognitoUsername);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenCognitoSignsTheUserIn_ShouldRevokeThatSession()
    {
        (User user, string token) = await AddUserWithLink();
        _harness.Cognito.SetSoftwareTokenMfa(user.CognitoUsername.Value, enabled: true);

        (await Complete(token)).IsOk.ShouldBeTrue();

        await _harness
            .Cognito.Mock.Received(1)
            .RevokeTokenAsync(
                Arg.Is<RevokeTokenRequest>(x => x.Token == _harness.Cognito.RefreshToken),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTokenIsWrong_ShouldRefuseWithoutCheckingThePassword()
    {
        (User user, _) = await AddUserWithLink();

        await ShouldRefuseLink("wrong-token", user);
        (await GetTokens()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CompleteMfaReset_WhenSeveralUsersHaveLinks_ShouldResetOnlyTheTokensUser()
    {
        (User user, string token) = await AddUserWithLink();
        (User other, _) = await AddUserWithLink();

        (await Complete(token)).IsOk.ShouldBeTrue();

        _harness.Cognito.GloballySignedOutUsers.ShouldBe([user.CognitoUsername.Value]);
        (await GetUser(other.Id)).TokensValidAfter.ShouldBeNull();
        (await GetTokens()).ShouldHaveSingleItem().UserId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTokenHasExpired_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        _harness.UpdateCurrentTime(_testTime.AddMinutes(30));

        await ShouldRefuseLink(token, user);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTokenWasReplaced_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        await Request(user.WorkEmail);

        await ShouldRefuseLink(token, user);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenUserWasDeactivatedAfterTheRequest_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        await _harness
            .GetClearedContext()
            .UserOrgMemberships.Where(x => x.UserId == user.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Status, UserOrgMembershipStatus.Deactivated),
                Ct
            );

        await ShouldRefuseLink(token, user);
    }

    // The change is recorded directly, so the link is still live: deleting it is only best effort.
    [Fact]
    public async Task CompleteMfaReset_WhenPasswordChangedButLinkSurvived_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        await _harness
            .GetClearedContext()
            .Users.Where(x => x.Id == user.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PasswordChangedAt, _testTime.AddMinutes(1)),
                Ct
            );

        await ShouldRefuseLink(token, user);
        (await GetTokens()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldDeleteOnlyThatUsersLink()
    {
        (User user, _) = await AddUserWithLink();
        (User other, _) = await AddUserWithLink();

        await _harness.PasswordSignIns.TrackPasswordChanged(user.Id, _testTime.AddMinutes(1));

        (await GetTokens()).ShouldHaveSingleItem().UserId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task RevokeIssuedTokens_ShouldDeleteOnlyThatUsersLink()
    {
        (User user, _) = await AddUserWithLink();
        (User other, _) = await AddUserWithLink();

        await _harness.GetClearedContext().RevokeIssuedTokens(user.Id, _testTime, Ct);

        (await GetTokens()).ShouldHaveSingleItem().UserId.ShouldBe(other.Id);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenLinkIsReused_ShouldRefuse()
    {
        (_, string token) = await AddUserWithLink();
        (await Complete(token)).IsOk.ShouldBeTrue();

        Result<CompleteMfaResetError> result = await Complete(token);

        result.Error.ShouldBeOfType<CompleteMfaResetError.InvalidLink>();
        (await GetResetAudits()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CompleteMfaReset_WhenAnotherRequestUsesTheLinkFirst_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Cognito.Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(async _ =>
            {
                await _harness.GetClearedContext().UserMfaResetTokens.ExecuteDeleteAsync(Ct);
                return new AdminInitiateAuthResponse
                {
                    ChallengeName = "SOFTWARE_TOKEN_MFA",
                    Session = Session,
                };
            });

        Result<CompleteMfaResetError> result = await Complete(token);

        result.Error.ShouldBeOfType<CompleteMfaResetError.InvalidLink>();
        await ShouldNotHaveReset(user);
    }

    // The change is recorded directly, so only the sign-in recheck can refuse the link.
    [Fact]
    public async Task CompleteMfaReset_WhenPasswordChangesDuringThePasswordCheck_ShouldRefuse()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Cognito.Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(async _ =>
            {
                await _harness
                    .GetClearedContext()
                    .Users.Where(x => x.Id == user.Id)
                    .ExecuteUpdateAsync(
                        s => s.SetProperty(x => x.PasswordChangedAt, _testTime.AddMinutes(1)),
                        Ct
                    );
                return new AdminInitiateAuthResponse
                {
                    ChallengeName = "SOFTWARE_TOKEN_MFA",
                    Session = Session,
                };
            });

        Result<CompleteMfaResetError> result = await Complete(token);

        result.Error.ShouldBeOfType<CompleteMfaResetError.InvalidLink>();
        await ShouldNotHaveReset(user);
        (await GetTokens()).ShouldHaveSingleItem().ExpiresAt.ShouldBeGreaterThan(_testTime);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenPasswordIsWrong_ShouldKeepTheLinkUsable()
    {
        (User user, string token) = await AddUserWithLink();

        Result<CompleteMfaResetError> result = await Complete(
            token,
            _harness.Cognito.InvalidPassword
        );

        result.Error.ShouldBeOfType<CompleteMfaResetError.IncorrectPassword>();
        await ShouldNotHaveReset(user);
        (await Complete(token)).IsOk.ShouldBeTrue();
    }

    [Fact]
    public async Task CompleteMfaReset_WhenCognitoThrottles_ShouldKeepTheLink()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Cognito.Mock.AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TooManyRequestsException("Slow down"));

        Result<CompleteMfaResetError> result = await Complete(token);

        result.Error.ShouldBeOfType<CompleteMfaResetError.TooManyRequests>();
        await ShouldNotHaveReset(user);
        (await GetTokens()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheCognitoResetFails_ShouldEndSessionsAuditAndKeepTheLinkUsable()
    {
        (User user, string token) = await AddUserWithLink();
        UserMfaResetToken original = (await GetTokens()).ShouldHaveSingleItem();
        _harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                _ =>
                    Task.FromException<AdminDeleteUserAttributesResponse>(
                        new InternalErrorException("Cognito unavailable")
                    ),
                _ => Task.FromResult(new AdminDeleteUserAttributesResponse())
            );

        await Should.ThrowAsync<InternalErrorException>(() => Complete(token));

        UserMfaResetToken restored = (await GetTokens()).ShouldHaveSingleItem();
        restored.ShouldBeEquivalentTo(original);
        (await GetUser(user.Id)).TokensValidAfter.ShouldBe(_testTime);
        UserAudit audit = (await GetResetAudits()).ShouldHaveSingleItem();
        audit.UserId.ShouldBe(user.Id);
        audit.UpdatedBy.ShouldBe(user.Id);
        audit.Notes.ShouldBe(MfaAuditWriter.MfaResetIncompleteNote);
        _harness.Emails.Sent.OfType<MfaResetCompletedEmail>().ShouldBeEmpty();

        (await Complete(token)).IsOk.ShouldBeTrue();
        (await GetTokens()).ShouldBeEmpty();
        List<UserAudit> audits = await GetResetAudits();
        audits
            .Select(x => x.Notes)
            .ShouldBe([MfaAuditWriter.MfaResetIncompleteNote, null], ignoreOrder: true);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenSessionsCannotBeRevoked_ShouldNotAuditAndKeepTheLink()
    {
        (User user, string token) = await AddUserWithLink();
        UserMfaResetToken original = (await GetTokens()).ShouldHaveSingleItem();
        await using AppDbContext context = Fixture.CreateContext(
            new BeforeCommandInterceptor(
                "UPDATE ukps.app_user",
                () => throw new InvalidOperationException("Sessions could not be revoked")
            )
        );
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(context);
        AddCognitoUser(harness, user);

        await Should.ThrowAsync<InvalidOperationException>(() =>
            harness.Service.CompleteMfaReset(
                new() { Token = token, Password = "current-password" },
                Ct
            )
        );

        await ShouldNotHaveReset(user);
        harness.Cognito.GloballySignedOutUsers.ShouldBeEmpty();
        UserMfaResetToken restored = (await GetTokens()).ShouldHaveSingleItem();
        restored.ShouldBeEquivalentTo(original);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheCognitoResetFailsAfterANewLinkIsSent_ShouldKeepTheNewLink()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<AdminDeleteUserAttributesResponse>>(async _ =>
            {
                await Request(user.WorkEmail);
                throw new InternalErrorException("Cognito unavailable");
            });

        await Should.ThrowAsync<InternalErrorException>(() => Complete(token));

        string newToken = SentTokens()[^1];
        newToken.ShouldNotBe(token);
        UserMfaResetToken stored = (await GetTokens()).ShouldHaveSingleItem();
        stored.TokenHash.ShouldBe(UserMfaResetToken.Hash(newToken));
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheCognitoResetFailsAfterANewLinkIsSentBeforeSessionsEnd_ShouldKeepTheNewLink()
    {
        (User user, string token) = await AddUserWithLink();
        await using AppDbContext context = Fixture.CreateContext(
            new BeforeCommandInterceptor("UPDATE ukps.app_user", () => Request(user.WorkEmail))
        );
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(context);
        AddCognitoUser(harness, user);
        harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InternalErrorException("Cognito unavailable"));

        await Should.ThrowAsync<InternalErrorException>(() =>
            harness.Service.CompleteMfaReset(
                new() { Token = token, Password = "current-password" },
                Ct
            )
        );

        string newToken = SentTokens()[^1];
        newToken.ShouldNotBe(token);
        UserMfaResetToken stored = (await GetTokens()).ShouldHaveSingleItem();
        stored.TokenHash.ShouldBe(UserMfaResetToken.Hash(newToken));
        stored.ExpiresAt.ShouldBeGreaterThan(_testTime);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheCognitoResetFailsAfterSessionsAreRevoked_ShouldNotRestoreTheLink()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<AdminDeleteUserAttributesResponse>>(async _ =>
            {
                await _harness.GetClearedContext().RevokeIssuedTokens(user.Id, _testTime, Ct);
                throw new InternalErrorException("Cognito unavailable");
            });

        await Should.ThrowAsync<InternalErrorException>(() => Complete(token));

        (await GetTokens()).ShouldBeEmpty();
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheLinkCannotBeRestored_ShouldLogAndThrowTheCognitoError()
    {
        (User user, string token) = await AddUserWithLink();
        int tokenUpdates = 0;
        // The first update uses up the link, the second restores it.
        await using AppDbContext context = Fixture.CreateContext(
            new BeforeCommandInterceptor(
                "UPDATE ukps.user_mfa_reset_token",
                () =>
                    ++tokenUpdates == 2
                        ? throw new InvalidOperationException("Token could not be restored")
                        : Task.CompletedTask
            )
        );
        ServiceTestHarness<MfaRecoveryService> harness = CreateHarness(context);
        AddCognitoUser(harness, user);
        harness
            .Cognito.Mock.AdminDeleteUserAttributesAsync(
                Arg.Any<AdminDeleteUserAttributesRequest>(),
                Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InternalErrorException("Cognito unavailable"));

        await Should.ThrowAsync<InternalErrorException>(() =>
            harness.Service.CompleteMfaReset(
                new() { Token = token, Password = "current-password" },
                Ct
            )
        );

        (await GetTokens()).ShouldHaveSingleItem().ExpiresAt.ShouldBe(_testTime);
        harness
            .Logs.Entries.Where(x =>
                x.Message.Contains("restore the MFA reset token", StringComparison.Ordinal)
            )
            .ShouldHaveSingleItem()
            .Message.ShouldContain($"user {user.Id}");
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheSignInLookupFails_ShouldThrowAndKeepTheLink()
    {
        (User user, string token) = await AddUserWithLink();
        DateTime expiresAt = (await GetTokens()).ShouldHaveSingleItem().ExpiresAt;
        _harness.ConfigureServices(x =>
            x.AddSingleton<IDbContextFactory<AppDbContext>>(new FailingDbContextFactory())
        );

        await Should.ThrowAsync<InvalidOperationException>(() => Complete(token));

        await ShouldNotHaveReset(user);
        (await GetTokens()).ShouldHaveSingleItem().ExpiresAt.ShouldBe(expiresAt);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheAuditFails_ShouldStillSucceedAndNotify()
    {
        (User user, string token) = await AddUserWithLink();
        // The first call is the password sign-in check, the second the audit.
        var factory = new FailingDbContextFactory(
            new SharedOptionsDbContextFactory(
                (DbContextOptions<AppDbContext>)Context.GetService<IDbContextOptions>()
            ),
            successfulCalls: 1
        );
        _harness.ConfigureServices(x => x.AddSingleton<IDbContextFactory<AppDbContext>>(factory));

        (await Complete(token)).IsOk.ShouldBeTrue();

        _harness.Emails.Sent.OfType<MfaResetCompletedEmail>().ShouldHaveSingleItem();
        ShouldHaveLoggedOneErrorFor(user);
    }

    [Fact]
    public async Task CompleteMfaReset_WhenTheEmailCannotBeSent_ShouldStillSucceed()
    {
        (User user, string token) = await AddUserWithLink();
        _harness
            .Emails.Mock.SendEmail(Arg.Any<SendEmailCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("Email service unavailable"));

        (await Complete(token)).IsOk.ShouldBeTrue();

        (await GetResetAudits()).ShouldHaveSingleItem();
        ShouldHaveLoggedOneErrorFor(user);
    }

    private Task<Result<CompleteMfaResetError>> Complete(
        string token,
        string password = "current-password"
    ) => _harness.Service.CompleteMfaReset(new() { Token = token, Password = password }, Ct);

    private async Task<(User User, string Token)> AddUserWithLink()
    {
        User user = await AddUser(UserOrgMembershipStatus.Active);
        AddCognitoUser(_harness, user);
        await SignIn(user);
        await Request(user.WorkEmail);
        return (user, SentTokens()[^1]);
    }

    private static void AddCognitoUser(ServiceTestHarness<MfaRecoveryService> harness, User user) =>
        harness.Cognito.AddCurrentUser(
            new MockUser
            {
                Username = user.CognitoUsername.Value,
                SubjectId = Guid.NewGuid().ToString(),
                Email = user.WorkEmail,
                EmailVerified = true,
            }
        );

    private Task<User> GetUser(int userId) =>
        _harness.GetClearedContext().Users.AsNoTracking().SingleAsync(x => x.Id == userId, Ct);

    private Task<List<UserAudit>> GetResetAudits() =>
        _harness
            .GetClearedContext()
            .UserAudits.AsNoTracking()
            .Where(x => x.EventType == IamEventType.MfaReset)
            .ToListAsync(Ct);

    private async Task ShouldRefuseLink(string token, User user)
    {
        Result<CompleteMfaResetError> result = await Complete(token);

        result.Error.ShouldBeOfType<CompleteMfaResetError.InvalidLink>();
        await _harness
            .Cognito.Mock.DidNotReceive()
            .AdminInitiateAuthAsync(
                Arg.Any<AdminInitiateAuthRequest>(),
                Arg.Any<CancellationToken>()
            );
        await ShouldNotHaveReset(user);
    }

    private async Task ShouldNotHaveReset(User user)
    {
        (await GetUser(user.Id)).TokensValidAfter.ShouldBeNull();
        _harness.Cognito.GloballySignedOutUsers.ShouldBeEmpty();
        (await GetResetAudits()).ShouldBeEmpty();
        _harness.Emails.Sent.OfType<MfaResetCompletedEmail>().ShouldBeEmpty();
    }

    private void ShouldHaveLoggedOneErrorFor(User user) =>
        _harness
            .Logs.Entries.Where(x => x.LogLevel == LogLevel.Error)
            .ShouldHaveSingleItem()
            .Message.ShouldContain($"user {user.Id}");

    private static Task<int> ChangeEmail(AppDbContext context, User user) =>
        context.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE ukps.app_user SET work_email = {"new-" + user.WorkEmail} WHERE id = {user.Id}",
            Ct
        );

    private Task Request(string email) =>
        _harness.Service.RequestMfaReset(new() { Email = email }, Ct);

    private async Task<User> AddUser(params UserOrgMembershipStatus[] statuses)
    {
        User user = await AddEntity(new UserFaker().Generate(), Ct);
        foreach (UserOrgMembershipStatus status in statuses)
        {
            Organisation organisation = await AddEntity(new OrganisationFaker().Generate(), Ct);
            await AddEntity(
                new UserOrgMembershipFaker()
                    .RuleFor(x => x.UserId, _ => user.Id)
                    .RuleFor(x => x.OrganisationId, _ => organisation.Id)
                    .RuleFor(x => x.Status, _ => status)
                    .Generate(),
                Ct
            );
        }
        return user;
    }

    private async Task SignIn(User user)
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(user.Id, Session, _testTime);
        (await _harness.PasswordSignIns.TrackMfaCompleted(user.Id, Session)).ShouldBeTrue();
    }

    private List<string> SentTokens() =>
        _harness
            .Emails.Sent.OfType<MfaResetRequestEmail>()
            .Select(x => x.MfaResetLink.AbsoluteUri[LinkPrefix.Length..])
            .ToList();

    private Task<List<UserMfaResetToken>> GetTokens() =>
        _harness.GetClearedContext().UserMfaResetTokens.AsNoTracking().ToListAsync(Ct);

    private async Task ShouldHaveDoneNothing()
    {
        _harness.Emails.Sent.ShouldBeEmpty();
        (await GetTokens()).ShouldBeEmpty();
    }

    private sealed class FailingTokenInterceptor()
        : BeforeCommandInterceptor(
            "INSERT INTO ukps.user_mfa_reset_token",
            () => throw new InvalidOperationException("Token could not be stored")
        );

    private class BeforeCommandInterceptor(string commandText, Func<Task> action)
        : DbCommandInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            if (command.CommandText.Contains(commandText, StringComparison.Ordinal))
            {
                await action();
            }
            return result;
        }
    }
}
