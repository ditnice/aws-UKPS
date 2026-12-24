using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using UKPS.Api.Application.Authentication;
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
            .Emails.Sent.Cast<MfaResetRequestEmail>()
            .Select(x => x.MfaResetLink.AbsoluteUri[LinkPrefix.Length..])
            .ToList();

    private Task<List<UserMfaResetToken>> GetTokens() =>
        _harness.GetClearedContext().UserMfaResetTokens.AsNoTracking().ToListAsync(Ct);

    private async Task ShouldHaveDoneNothing()
    {
        _harness.Emails.Sent.ShouldBeEmpty();
        (await GetTokens()).ShouldBeEmpty();
    }

    private sealed class FailingTokenInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) =>
            command.CommandText.Contains(
                "INSERT INTO ukps.user_mfa_reset_token",
                StringComparison.Ordinal
            )
                ? throw new InvalidOperationException("Token could not be stored")
                : ValueTask.FromResult(result);
    }
}
