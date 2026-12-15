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

    [Fact]
    public void NewUser_IsNotSignedIn()
    {
        CreateUser().PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public void RecordSignIn_DoesNotChangePasswordSignInState()
    {
        User user = CreateUser();

        user.RecordSignIn(_now);

        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
    }

    [Fact]
    public void RecordSignedInWithCurrentPassword_IsSignedIn()
    {
        User user = CreateUser();

        user.RecordSignedInWithCurrentPassword();

        user.PasswordSignInState.ShouldBe(PasswordSignInState.SignedIn);
    }

    [Fact]
    public void RecordPasswordChanged_AfterSignIn_IsNotSignedIn()
    {
        User user = CreateUser();
        user.RecordSignedInWithCurrentPassword();

        user.RecordPasswordChanged(_now.AddMinutes(1));

        user.PasswordSignInState.ShouldBe(PasswordSignInState.NotSignedIn);
        user.PasswordVersion.ShouldBe(1);
        user.PasswordChangedAt.ShouldBe(_now.AddMinutes(1));
        user.UpdatedAt.ShouldBe(_now.AddMinutes(1));
    }
}
