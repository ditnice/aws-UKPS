using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class SessionTrackerTests : DatabaseTestBase
{
    private const string Session = "authentication-session";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DateTime _testTime = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);
    private readonly IServiceTestHarness<SessionTracker> _harness;
    private User _user = null!;

    public SessionTrackerTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<SessionTracker>(Context).UpdateCurrentTime(_testTime);
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _user = await AddEntity(new UserFaker().Generate(), Ct);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenNoSession_ShouldCreateOne()
    {
        await _harness.Sessions.TrackPasswordChecked(_user.Id, Session, Ct);

        UserSession session = (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull();
        session.SessionHash.ShouldBe(UserSession.Hash(Session));
        session.PasswordCheckPassedAt.ShouldBe(_testTime);
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenSessionExists_ShouldReplaceIt()
    {
        await SignIn(Session);
        DateTime later = _testTime.AddHours(1);
        _harness.UpdateCurrentTime(later);

        await _harness.Sessions.TrackPasswordChecked(_user.Id, "new-session", Ct);

        (await _harness.GetClearedContext().UserSessions.CountAsync(Ct)).ShouldBe(1);
        UserSession session = (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull();
        session.SessionHash.ShouldBe(UserSession.Hash("new-session"));
        session.PasswordCheckPassedAt.ShouldBe(later);
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionMatches_ShouldCompleteSignIn()
    {
        await _harness.Sessions.TrackPasswordChecked(_user.Id, Session, Ct);

        bool tracked = await _harness.Sessions.TrackMfaCompleted(_user.Id, Session, Ct);

        tracked.ShouldBeTrue();
        UserSession session = (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBe(_testTime);
        session.SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionDiffers_ShouldReturnFalseAndNotComplete()
    {
        await _harness.Sessions.TrackPasswordChecked(_user.Id, Session, Ct);

        bool tracked = await _harness.Sessions.TrackMfaCompleted(_user.Id, "other-session", Ct);

        tracked.ShouldBeFalse();
        (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull().MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenNoSession_ShouldReturnFalseAndNotCreateOne()
    {
        bool tracked = await _harness.Sessions.TrackMfaCompleted(_user.Id, Session, Ct);

        tracked.ShouldBeFalse();
        (await _harness.GetUserSession(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldResetTheSession()
    {
        await SignIn(Session);

        await _harness.Sessions.TrackPasswordChanged(_user.Id);

        UserSession session = (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull();
        session.SessionHash.ShouldBeNull();
        session.PasswordCheckPassedAt.ShouldBeNull();
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChanged_WhenNoSession_ShouldDoNothing()
    {
        await _harness.Sessions.TrackPasswordChanged(_user.Id);

        (await _harness.GetUserSession(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_ShouldNotSaveUnrelatedPendingChangesOnTheRequestContext()
    {
        User unsaved = new UserFaker().Generate();
        Context.Users.Add(unsaved);

        await _harness.Sessions.TrackPasswordChecked(_user.Id, Session, Ct);

        (
            await _harness
                .GetClearedContext()
                .Users.AnyAsync(x => x.WorkEmail == unsaved.WorkEmail, Ct)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenCalledConcurrentlyWithNoSession_ShouldCreateOneSession()
    {
        await Task.WhenAll(
            Enumerable
                .Range(0, 5)
                .Select(i => _harness.Sessions.TrackPasswordChecked(_user.Id, $"session-{i}", Ct))
        );

        (await _harness.GetClearedContext().UserSessions.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenCalledConcurrentlyWithASession_ShouldSucceed()
    {
        await SignIn(Session);

        await Task.WhenAll(
            Enumerable
                .Range(0, 5)
                .Select(i => _harness.Sessions.TrackPasswordChecked(_user.Id, $"session-{i}", Ct))
        );

        UserSession session = (await _harness.GetUserSession(_user.Id)).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBeNull();
    }

    private async Task SignIn(string session)
    {
        await _harness.Sessions.TrackPasswordChecked(_user.Id, session, Ct);
        (await _harness.Sessions.TrackMfaCompleted(_user.Id, session, Ct)).ShouldBeTrue();
    }
}
