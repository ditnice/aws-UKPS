using Shouldly;
using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Tests.Persistence.Entities;

public class UserSessionTests
{
    private const string Session = "authentication-session";
    private readonly DateTime _now = new(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void MarkPasswordChecked_ShouldStoreHashedSessionNotTheRawValue()
    {
        UserSession session = new() { UserId = 1 };

        session.MarkPasswordChecked(Session, _now);

        session.SessionHash.ShouldBe(UserSession.Hash(Session));
        session.SessionHash.ShouldNotBe(Session);
        session.SessionHash!.Length.ShouldBe(64);
        session.PasswordCheckPassedAt.ShouldBe(_now);
        session.MfaCompletedAt.ShouldBeNull();
        session.SignedInWithCurrentPassword.ShouldBeFalse();
    }

    [Fact]
    public void MarkMfaCompleted_WhenSessionMatches_ShouldCompleteSignIn()
    {
        UserSession session = new() { UserId = 1 };
        session.MarkPasswordChecked(Session, _now);

        session.MarkMfaCompleted(Session, _now.AddMinutes(1)).ShouldBeTrue();

        session.MfaCompletedAt.ShouldBe(_now.AddMinutes(1));
        session.SignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public void MarkMfaCompleted_WhenSessionDiffers_ShouldNotComplete()
    {
        UserSession session = new() { UserId = 1 };
        session.MarkPasswordChecked(Session, _now);

        session.MarkMfaCompleted("other-session", _now).ShouldBeFalse();

        session.MfaCompletedAt.ShouldBeNull();
        session.SignedInWithCurrentPassword.ShouldBeFalse();
    }

    [Fact]
    public void MarkMfaCompleted_WhenPasswordNotChecked_ShouldNotComplete()
    {
        UserSession session = new() { UserId = 1 };

        session.MarkMfaCompleted(Session, _now).ShouldBeFalse();

        session.MfaCompletedAt.ShouldBeNull();
    }

    [Fact]
    public void MarkPasswordChecked_WhenMfaAlreadyCompleted_ShouldStartANewSignIn()
    {
        UserSession session = new() { UserId = 1 };
        session.MarkPasswordChecked(Session, _now);
        session.MarkMfaCompleted(Session, _now);

        session.MarkPasswordChecked("new-session", _now.AddHours(1));

        session.MfaCompletedAt.ShouldBeNull();
        session.PasswordCheckPassedAt.ShouldBe(_now.AddHours(1));
        session.MarkMfaCompleted(Session, _now).ShouldBeFalse();
        session.MarkMfaCompleted("new-session", _now).ShouldBeTrue();
    }

    [Fact]
    public void Reset_ShouldClearSignIn()
    {
        UserSession session = new() { UserId = 1 };
        session.MarkPasswordChecked(Session, _now);
        session.MarkMfaCompleted(Session, _now);

        session.Reset();

        session.SessionHash.ShouldBeNull();
        session.PasswordCheckPassedAt.ShouldBeNull();
        session.MfaCompletedAt.ShouldBeNull();
        session.SignedInWithCurrentPassword.ShouldBeFalse();
        session.MarkMfaCompleted(Session, _now).ShouldBeFalse();
    }
}
