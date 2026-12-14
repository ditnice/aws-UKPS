using Bogus;
using Shouldly;
using UKPS.Api.Persistence.Data.Fakers;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.AssertionHelpers;

namespace UKPS.Api.Tests.Persistence.Entities.Identity;

public class UserAuditTests
{
    private const int UserId = 31;
    private const int ChampionId = 15;
    private const int OrganisationId = 42;
    private const int OtherOrganisationId = 43;
    private static readonly DateTime _now = new(2027, 1, 15, 16, 45, 0, DateTimeKind.Utc);
    private static readonly TimeSpan _timeout = TimeSpan.FromHours(1);
    private static readonly Faker _faker = new();

    private static UserOrgMembership Membership(
        int organisationId,
        UserOrgMembershipStatus status,
        UserRole userRole = UserRole.Standard
    ) =>
        new UserOrgMembershipFaker()
            .RuleFor(m => m.OrganisationId, _ => organisationId)
            .RuleFor(m => m.Status, _ => status)
            .RuleFor(m => m.UserRole, _ => userRole)
            .RuleFor(
                m => m.Organisation,
                _ =>
                    new OrganisationFaker()
                        .RuleFor(o => o.Id, _ => organisationId)
                        .RuleFor(o => o.Status, _ => UserOrgStatus.Active)
                        .Generate()
            )
            .Generate();

    private static User UserWith(params UserOrgMembership[] memberships)
    {
        User user = new UserFaker()
            .RuleFor(u => u.Id, _ => UserId)
            .RuleFor(u => u.UserOrgMemberships, _ => [.. memberships])
            .Generate();
        foreach (UserOrgMembership membership in memberships)
        {
            membership.User = user;
        }

        return user;
    }

    private static (
        int? OrganisationId,
        IamEventType EventType,
        string? FieldPath,
        string? OldValue,
        string? NewValue,
        int? UpdatedBy
    ) Summary(UserAudit audit) =>
        (
            audit.OrganisationId,
            audit.EventType,
            audit.FieldPath,
            audit.OldValue,
            audit.NewValue,
            audit.UpdatedBy
        );

    [Fact]
    public void FinaliseSetup_AuditsEachMembershipAsTheUser()
    {
        User user = UserWith(
            Membership(OrganisationId, UserOrgMembershipStatus.AwaitingSetup),
            Membership(OtherOrganisationId, UserOrgMembershipStatus.AwaitingSetup)
        );

        user.FinaliseSetup(_now);

        user.UserAudits.Select(Summary)
            .ShouldBe([
                (
                    OrganisationId,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    "AwaitingSetup",
                    "Active",
                    UserId
                ),
                (
                    OtherOrganisationId,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    "AwaitingSetup",
                    "Active",
                    UserId
                ),
            ]);
        user.UserAudits.ShouldAllBe(a => a.UpdatedAt == _now);
    }

    [Fact]
    public void RecordSignIn_InactiveMembership_AuditsItBecomingActive()
    {
        User user = UserWith(
            Membership(OrganisationId, UserOrgMembershipStatus.Inactive),
            Membership(OtherOrganisationId, UserOrgMembershipStatus.Active)
        );

        user.RecordSignIn(_now);

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    OrganisationId,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    "Inactive",
                    "Active",
                    UserId
                )
            );
    }

    [Fact]
    public void TryAddMembership_AuditsTheNewMembership()
    {
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));

        user.TryAddMembership(OtherOrganisationId, ChampionId, _now).ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    OtherOrganisationId,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    null,
                    "Active",
                    ChampionId
                )
            );
    }

    [Fact]
    public void TryAddMembership_ExistingMembership_AddsNoAudit()
    {
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));

        user.TryAddMembership(OrganisationId, ChampionId, _now).ShouldBeFalse();

        user.UserAudits.ShouldBeEmpty();
    }

    [Fact]
    public void CreateInitialisedUser_AuditsCreation()
    {
        User user = User.CreateInitialisedUser(
            new CreateInitialisedUserCommand
            {
                OnboardingFlow = OnboardingFlow.Invite,
                CognitoUsername = CognitoUsername.GenerateNew(),
                Now = _now,
                CurrentUserId = ChampionId,
                FullName = _faker.Name.FullName(),
                WorkEmail = _faker.Internet.Email(),
                WorkTelephone = new TelephoneNumberFaker().Generate(),
                OrganisationId = OrganisationId,
            }
        );

        UserAudit audit = user.UserAudits.ShouldHaveSingleItem();
        Summary(audit)
            .ShouldBe((OrganisationId, IamEventType.Created, null, null, null, ChampionId));
        audit.UpdatedAt.ShouldBe(_now);
    }

    [Fact]
    public void UpdateDetails_AuditsEachChangedField()
    {
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));
        string oldFullName = user.FullName;
        string? oldWorkTelephone = user.WorkTelephone;
        string newFullName = _faker.Name.FullName();
        string newWorkTelephone = _faker.Phone.PhoneNumber();

        user.UpdateDetails(newFullName, newWorkTelephone, UserId, _now);

        user.UserAudits.Select(Summary)
            .ShouldBe([
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.FullName,
                    oldFullName,
                    newFullName,
                    UserId
                ),
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.WorkTelephone,
                    oldWorkTelephone,
                    newWorkTelephone,
                    UserId
                ),
            ]);
    }

    [Fact]
    public void UpdateDetails_OnlyNameChanged_AuditsOnlyTheName()
    {
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));

        user.UpdateDetails(_faker.Name.FullName(), user.WorkTelephone, UserId, _now);

        user.UserAudits.ShouldHaveSingleItem().FieldPath.ShouldBe(UserAuditFieldPaths.FullName);
    }

    [Fact]
    public void UpdateDetails_NothingChanged_AddsNoAudit()
    {
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));

        user.UpdateDetails(user.FullName, user.WorkTelephone, UserId, _now);

        user.UserAudits.ShouldBeEmpty();
    }

    [Fact]
    public void CompletePendingEmail_AuditsTheNewEmailAsTheUser()
    {
        const string VerificationToken = "verification-token";
        User user = UserWith(Membership(OrganisationId, UserOrgMembershipStatus.Active));
        string oldWorkEmail = user.WorkEmail;
        string newWorkEmail = _faker.Internet.Email();
        user.UpdateEmail(newWorkEmail, VerificationToken, _now);
        user.TryMarkPendingEmailAsVerified(VerificationToken, _now, _timeout).ShouldBeSuccess();

        user.CompletePendingEmail(_now, _timeout).ShouldBeSuccess();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.WorkEmail,
                    oldWorkEmail,
                    newWorkEmail,
                    UserId
                )
            );
    }

    [Fact]
    public void ChangeRole_AuditsTheRoleChange()
    {
        UserOrgMembership membership = Membership(OrganisationId, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.ChangeRole(UserRole.Champion, ChampionId, _now);

        membership.UserRole.ShouldBe(UserRole.Champion);
        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    OrganisationId,
                    IamEventType.RoleChanged,
                    UserAuditFieldPaths.MembershipUserRole,
                    "Standard",
                    "Champion",
                    ChampionId
                )
            );
    }

    [Fact]
    public void ChangeRole_SameRole_AddsNoAudit()
    {
        UserOrgMembership membership = Membership(OrganisationId, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.ChangeRole(UserRole.Standard, ChampionId, _now);

        user.UserAudits.ShouldBeEmpty();
    }

    [Fact]
    public void TryDeactivate_AuditsTheMembershipBeingDisabled()
    {
        UserOrgMembership membership = Membership(OrganisationId, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.TryDeactivate(ChampionId, _now).Success.ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    OrganisationId,
                    IamEventType.Disabled,
                    UserAuditFieldPaths.MembershipStatus,
                    "Active",
                    "Deactivated",
                    ChampionId
                )
            );
    }

    [Fact]
    public void TryReactivate_AuditsTheMembershipBeingEnabled()
    {
        UserOrgMembership membership = Membership(
            OrganisationId,
            UserOrgMembershipStatus.Deactivated
        );
        User user = UserWith(membership);

        membership.TryReactivate(ChampionId, _now).Success.ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    OrganisationId,
                    IamEventType.Enabled,
                    UserAuditFieldPaths.MembershipStatus,
                    "Deactivated",
                    "Active",
                    ChampionId
                )
            );
    }

    [Fact]
    public void TryDeactivate_NotAllowed_AddsNoAudit()
    {
        UserOrgMembership membership = Membership(
            OrganisationId,
            UserOrgMembershipStatus.AwaitingSetup
        );
        User user = UserWith(membership);

        membership.TryDeactivate(ChampionId, _now).Success.ShouldBeFalse();

        user.UserAudits.ShouldBeEmpty();
    }
}
