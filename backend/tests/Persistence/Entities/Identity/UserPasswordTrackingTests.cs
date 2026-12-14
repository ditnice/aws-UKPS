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
    public void NewUser_HasNotSignedInWithCurrentPassword()
    {
        CreateUser().HasSignedInWithCurrentPassword.ShouldBeFalse();
    }

    [Fact]
    public void RecordSignIn_MarksSignedInWithCurrentPassword()
    {
        User user = CreateUser();

        user.RecordSignIn(_now);

        user.HasSignedInWithCurrentPassword.ShouldBeTrue();
    }

    [Fact]
    public void RecordPasswordChanged_AfterSignIn_ClearsSignedInWithCurrentPassword()
    {
        User user = CreateUser();
        user.RecordSignIn(_now);

        user.RecordPasswordChanged(_now.AddMinutes(1));

        user.HasSignedInWithCurrentPassword.ShouldBeFalse();
        user.UpdatedAt.ShouldBe(_now.AddMinutes(1));
    }
}
