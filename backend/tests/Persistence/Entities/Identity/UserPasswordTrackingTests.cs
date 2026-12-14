using Shouldly;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Persistence.Entities.Identity;

public class UserPasswordTrackingTests
{
    private static readonly DateTime _now = new(2027, 1, 15, 16, 45, 0, DateTimeKind.Utc);

    private static User CreateUser() =>
        new UserFaker()
            .RuleFor(
                u => u.UserOrgMemberships,
                _ =>
                    [
                        new UserOrgMembershipFaker()
                            .RuleFor(m => m.Status, _ => UserOrgMembershipStatus.Active)
                            .RuleFor(m => m.Organisation, _ => new OrganisationFaker().Generate())
                            .Generate(),
                    ]
            )
            .Generate();

    private const string Session = "session";

    [Fact]
    public void NewUser_IsNotSignedIn()
    {
        CreateUser().PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public void RecordMultiFactorAuthenticationPassed_WithoutPasswordVerified_StaysNotSignedIn()
    {
        User user = CreateUser();

        user.RecordMultiFactorAuthenticationPassed(Session);

        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public void RecordMultiFactorAuthenticationPassed_ForVerifiedSession_IsSignedIn()
    {
        User user = CreateUser();
        user.RecordPasswordVerified(Session);

        user.RecordMultiFactorAuthenticationPassed(Session);

        user.PasswordSignInState.ShouldBe(PasswordSignInState.SignedIn);
        user.HasSignedInWithCurrentPassword.ShouldBeTrue();
        user.PasswordVerifiedSessionHash.ShouldBeNull();
    }

    [Fact]
    public void RecordMultiFactorAuthenticationPassed_ForOtherSession_StaysPasswordVerified()
    {
        User user = CreateUser();
        user.RecordPasswordVerified(Session);

        user.RecordMultiFactorAuthenticationPassed("other-session");

        user.PasswordSignInState.ShouldBe(PasswordSignInState.PasswordVerified);
    }

    [Fact]
    public void RecordMultiFactorAuthenticationPassed_WhenPasswordChangedSinceVerified_StaysNotSignedIn()
    {
        User user = CreateUser();
        user.RecordPasswordVerified(Session);
        user.RecordPasswordChanged(_now);

        user.RecordMultiFactorAuthenticationPassed(Session);

        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public void RecordMultiFactorAuthenticationPassed_ForSessionVerifiedBeforePasswordChange_StaysPasswordVerified()
    {
        User user = CreateUser();
        user.RecordPasswordVerified("old-password-session");
        user.RecordPasswordChanged(_now);
        user.RecordPasswordVerified(Session);

        user.RecordMultiFactorAuthenticationPassed("old-password-session");

        user.PasswordSignInState.ShouldBe(PasswordSignInState.PasswordVerified);
    }

    [Fact]
    public void RecordPasswordVerified_WhenSignedIn_StaysSignedInAndReportsNoChange()
    {
        User user = CreateUser();
        user.RecordSignedInWithCurrentPassword();

        user.RecordPasswordVerified(Session).ShouldBeFalse();

        user.PasswordSignInState.ShouldBe(PasswordSignInState.SignedIn);
        user.PasswordVerifiedSessionHash.ShouldBeNull();
    }

    [Fact]
    public void RecordSignIn_DoesNotChangePasswordSignInState()
    {
        User user = CreateUser();
        user.RecordPasswordVerified(Session);

        user.RecordSignIn(_now);

        user.PasswordSignInState.ShouldBe(PasswordSignInState.PasswordVerified);
    }

    [Fact]
    public void RecordPasswordChanged_AfterSignIn_IsNotSignedIn()
    {
        User user = CreateUser();
        user.RecordSignedInWithCurrentPassword();

        user.RecordPasswordChanged(_now.AddMinutes(1));

        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
        user.UpdatedAt.ShouldBe(_now.AddMinutes(1));
    }
}
