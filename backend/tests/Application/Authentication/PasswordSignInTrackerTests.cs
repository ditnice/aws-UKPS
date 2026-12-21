using Microsoft.EntityFrameworkCore;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Tests.Utilities.Fixtures;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.Authentication;

[Collection(DatabaseCollection.Name)]
public class PasswordSignInTrackerTests : DatabaseTestBase
{
    private const string Session = "authentication-session";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DateTime _testTime = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);
    private readonly IServiceTestHarness<PasswordSignInTracker> _harness;
    private User _user = null!;

    public PasswordSignInTrackerTests(PostgresFixture fixture)
        : base(fixture)
    {
        _harness = new ServiceTestHarness<PasswordSignInTracker>(Context).UpdateCurrentTime(
            _testTime
        );
    }

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        _user = await AddEntity(new UserFaker().Generate(), Ct);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenNoSession_ShouldCreateOne()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.SessionHash.ShouldBe(PasswordSignInAttempt.Hash(Session));
        session.PasswordCheckPassedAt.ShouldBe(_testTime);
        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenAnotherUnverifiedSessionExists_ShouldAddANewOneAndKeepTheOther()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);
        DateTime later = _testTime.AddHours(1);
        _harness.UpdateCurrentTime(later);

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, "new-session", Ct);

        List<PasswordSignInAttempt> sessions = await _harness.GetPasswordSignInAttempts(_user.Id);
        sessions.Count.ShouldBe(2);
        sessions[0].SessionHash.ShouldBe(PasswordSignInAttempt.Hash(Session));
        sessions[1].SessionHash.ShouldBe(PasswordSignInAttempt.Hash("new-session"));
        sessions[1].PasswordCheckPassedAt.ShouldBe(later);
        sessions[1].MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenSameUnverifiedSessionExists_ShouldRestartItsSignIn()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);
        DateTime later = _testTime.AddHours(1);
        _harness.UpdateCurrentTime(later);

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.PasswordCheckPassedAt.ShouldBe(later);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenAVerifiedSessionExists_ShouldNotAddANewOne()
    {
        await SignIn(Session);
        _harness.UpdateCurrentTime(_testTime.AddHours(1));

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, "new-session", Ct);

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempts(_user.Id)
        ).ShouldHaveSingleItem();
        session.SessionHash.ShouldBe(PasswordSignInAttempt.Hash(Session));
        session.SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenSameSessionIsVerified_ShouldLeaveItUnchanged()
    {
        await SignIn(Session);
        _harness.UpdateCurrentTime(_testTime.AddHours(1));

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.PasswordCheckPassedAt.ShouldBe(_testTime);
        session.SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenAnotherUsersSessionIsVerified_ShouldStillTrack()
    {
        User other = await AddEntity(new UserFaker().Generate(), Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(other.Id, Session, Ct);
        await _harness.PasswordSignIns.TrackMfaCompleted(other.Id, Session, Ct);

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionMatches_ShouldCompleteSignIn()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session, Ct);

        tracked.ShouldBeTrue();
        PasswordSignInAttempt session = (
            await _harness.GetPasswordSignInAttempt(_user.Id)
        ).ShouldNotBeNull();
        session.MfaCompletedAt.ShouldBe(_testTime);
        session.SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionDiffers_ShouldReturnFalseAndNotComplete()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(
            _user.Id,
            "other-session",
            Ct
        );

        tracked.ShouldBeFalse();
        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSeveralSessions_ShouldCompleteOnlyTheMatchingOne()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, "other-session", Ct);

        (
            await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "other-session", Ct)
        ).ShouldBeTrue();

        List<PasswordSignInAttempt> sessions = await _harness.GetPasswordSignInAttempts(_user.Id);
        sessions[0].SignedInWithCurrentPassword.ShouldBeFalse();
        sessions[1].SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionBelongsToAnotherUser_ShouldReturnFalse()
    {
        User other = await AddEntity(new UserFaker().Generate(), Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(other.Id, Session, Ct);

        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenNoSession_ShouldReturnFalseAndNotCreateOne()
    {
        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session, Ct);

        tracked.ShouldBeFalse();
        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldDeleteAllTheUsersAttempts()
    {
        User other = await AddEntity(new UserFaker().Generate(), Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, "other-session", Ct);
        await SignIn(Session);
        await _harness.PasswordSignIns.TrackPasswordChecked(other.Id, Session, Ct);

        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id);

        (await _harness.GetPasswordSignInAttempts(_user.Id)).ShouldBeEmpty();
        (await _harness.GetPasswordSignInAttempts(other.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TrackPasswordChanged_WhenNoSession_ShouldDoNothing()
    {
        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id);

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_ShouldNotSaveUnrelatedPendingChangesOnTheRequestContext()
    {
        User unsaved = new UserFaker().Generate();
        Context.Users.Add(unsaved);

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct);

        (
            await _harness
                .GetClearedContext()
                .Users.AnyAsync(x => x.WorkEmail == unsaved.WorkEmail, Ct)
        ).ShouldBeFalse();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenCalledConcurrentlyForDifferentSessions_ShouldCreateOneEach()
    {
        await Task.WhenAll(
            Enumerable
                .Range(0, 5)
                .Select(i =>
                    _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, $"session-{i}", Ct)
                )
        );

        (await _harness.GetPasswordSignInAttempts(_user.Id)).Count.ShouldBe(5);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenCalledConcurrentlyForTheSameSession_ShouldCreateOneSession()
    {
        await Task.WhenAll(
            Enumerable
                .Range(0, 5)
                .Select(_ => _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, Ct))
        );

        (await _harness.GetPasswordSignInAttempts(_user.Id)).ShouldHaveSingleItem();
    }

    private async Task SignIn(string session)
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, session, Ct);
        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, session, Ct)).ShouldBeTrue();
    }
}
