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
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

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
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );
        DateTime later = _testTime.AddHours(1);
        _harness.UpdateCurrentTime(later);

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "new-session",
            _harness.CurrentTime
        );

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
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );
        DateTime later = _testTime.AddHours(1);
        _harness.UpdateCurrentTime(later);

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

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

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "new-session",
            _harness.CurrentTime
        );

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

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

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
        await _harness.PasswordSignIns.TrackPasswordChecked(
            other.Id,
            Session,
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackMfaCompleted(other.Id, Session);

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionMatches_ShouldCompleteSignIn()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session);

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
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "other-session");

        tracked.ShouldBeFalse();
        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSeveralSessions_ShouldCompleteOnlyTheMatchingOne()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "other-session",
            _harness.CurrentTime
        );

        (
            await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, "other-session")
        ).ShouldBeTrue();

        List<PasswordSignInAttempt> sessions = await _harness.GetPasswordSignInAttempts(_user.Id);
        sessions[0].SignedInWithCurrentPassword.ShouldBeFalse();
        sessions[1].SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenSessionBelongsToAnotherUser_ShouldReturnFalse()
    {
        User other = await AddEntity(new UserFaker().Generate(), Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(
            other.Id,
            Session,
            _harness.CurrentTime
        );

        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session)).ShouldBeFalse();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenNoSession_ShouldReturnFalseAndNotCreateOne()
    {
        bool tracked = await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session);

        tracked.ShouldBeFalse();
        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldDeleteAllTheUsersAttempts()
    {
        User other = await AddEntity(new UserFaker().Generate(), Ct);
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "other-session",
            _harness.CurrentTime
        );
        await SignIn(Session);
        await _harness.PasswordSignIns.TrackPasswordChecked(
            other.Id,
            Session,
            _harness.CurrentTime
        );

        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id, _harness.CurrentTime);

        (await _harness.GetPasswordSignInAttempts(_user.Id)).ShouldBeEmpty();
        (await _harness.GetPasswordSignInAttempts(other.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldKeepAttemptsCheckedAfterTheChange()
    {
        DateTime changedAt = _testTime.AddMinutes(-1);
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id, changedAt);

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldNotBeNull();
        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session)).ShouldBeTrue();
    }

    [Fact]
    public async Task TrackPasswordChanged_ShouldRecordWhenThePasswordChanged()
    {
        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id, _harness.CurrentTime);

        (
            await Context.Users.AsNoTracking().SingleAsync(x => x.Id == _user.Id, Ct)
        ).PasswordChangedAt.ShouldBe(_testTime);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenVerifiedAttemptPredatesPasswordChange_ShouldAddANewOne()
    {
        await SignIn(Session);
        // Password changed but the cleanup failed, so the old attempt is left behind.
        DateTime changedAt = _testTime.AddMinutes(30);
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PasswordChangedAt, changedAt), Ct);
        _harness.UpdateCurrentTime(_testTime.AddHours(1));

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            "new-session",
            _harness.CurrentTime
        );

        (await _harness.GetPasswordSignInAttempts(_user.Id)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenTrackingFails_ShouldNotThrow()
    {
        const int missingUserId = -1;

        await Should.NotThrowAsync(() =>
            _harness.PasswordSignIns.TrackPasswordChecked(
                missingUserId,
                Session,
                _harness.CurrentTime
            )
        );
    }

    [Fact]
    public async Task TrackPasswordChanged_WhenNoSession_ShouldDoNothing()
    {
        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id, _harness.CurrentTime);

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChecked_ShouldNotSaveUnrelatedPendingChangesOnTheRequestContext()
    {
        User unsaved = new UserFaker().Generate();
        Context.Users.Add(unsaved);

        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );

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
                    _harness.PasswordSignIns.TrackPasswordChecked(
                        _user.Id,
                        $"session-{i}",
                        _harness.CurrentTime
                    )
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
                .Select(_ =>
                    _harness.PasswordSignIns.TrackPasswordChecked(
                        _user.Id,
                        Session,
                        _harness.CurrentTime
                    )
                )
        );

        (await _harness.GetPasswordSignInAttempts(_user.Id)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task TrackPasswordChecked_WhenCheckPredatesPasswordChange_ShouldNotTrack()
    {
        DateTime checkedAt = _testTime;
        _harness.UpdateCurrentTime(_testTime.AddMinutes(1));
        await _harness.PasswordSignIns.TrackPasswordChanged(_user.Id, _harness.CurrentTime);

        await _harness.PasswordSignIns.TrackPasswordChecked(_user.Id, Session, checkedAt);

        (await _harness.GetPasswordSignInAttempt(_user.Id)).ShouldBeNull();
    }

    [Fact]
    public async Task TrackMfaCompleted_WhenPasswordCheckPredatesPasswordChange_ShouldReturnFalse()
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            Session,
            _harness.CurrentTime
        );
        // Password changed but the cleanup failed, so the old attempt is left behind.
        await Context
            .Users.Where(x => x.Id == _user.Id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(x => x.PasswordChangedAt, _testTime.AddMinutes(1)),
                Ct
            );
        _harness.UpdateCurrentTime(_testTime.AddMinutes(2));

        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, Session)).ShouldBeFalse();

        (await _harness.GetPasswordSignInAttempt(_user.Id))
            .ShouldNotBeNull()
            .MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public async Task TrackPasswordChanged_WhenTrackingFails_ShouldNotThrow()
    {
        const int missingUserId = -1;

        await Should.NotThrowAsync(() =>
            _harness.PasswordSignIns.TrackPasswordChanged(missingUserId, _harness.CurrentTime)
        );
    }

    private async Task SignIn(string session)
    {
        await _harness.PasswordSignIns.TrackPasswordChecked(
            _user.Id,
            session,
            _harness.CurrentTime
        );
        (await _harness.PasswordSignIns.TrackMfaCompleted(_user.Id, session)).ShouldBeTrue();
    }
}
