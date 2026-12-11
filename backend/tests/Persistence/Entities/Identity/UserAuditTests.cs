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
    private static readonly DateTime Now = new(2027, 1, 15, 16, 45, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Timeout = TimeSpan.FromHours(1);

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
            .RuleFor(u => u.FullName, _ => "Sam Patel")
            .RuleFor(u => u.WorkTelephone, _ => "07845796824")
            .RuleFor(u => u.WorkEmail, _ => "sam.patel@acme.example")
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
            Membership(42, UserOrgMembershipStatus.AwaitingSetup),
            Membership(43, UserOrgMembershipStatus.AwaitingSetup)
        );

        user.FinaliseSetup(Now);

        user.UserAudits.Select(Summary)
            .ShouldBe([
                (
                    42,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    "AwaitingSetup",
                    "Active",
                    UserId
                ),
                (
                    43,
                    IamEventType.StatusChanged,
                    UserAuditFieldPaths.MembershipStatus,
                    "AwaitingSetup",
                    "Active",
                    UserId
                ),
            ]);
        user.UserAudits.ShouldAllBe(a => a.UpdatedAt == Now);
    }

    [Fact]
    public void RecordSignIn_InactiveMembership_AuditsItBecomingActive()
    {
        User user = UserWith(
            Membership(42, UserOrgMembershipStatus.Inactive),
            Membership(43, UserOrgMembershipStatus.Active)
        );

        user.RecordSignIn(Now);

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    42,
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
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));

        user.TryAddMembership(43, ChampionId, Now).ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    43,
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
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));

        user.TryAddMembership(42, ChampionId, Now).ShouldBeFalse();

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
                Now = Now,
                CurrentUserId = ChampionId,
                FullName = "Sam Patel",
                WorkEmail = "sam.patel@acme.example",
                WorkTelephone = "07845796824",
                OrganisationId = 42,
            }
        );

        UserAudit audit = user.UserAudits.ShouldHaveSingleItem();
        Summary(audit).ShouldBe((42, IamEventType.Created, null, null, null, ChampionId));
        audit.UpdatedAt.ShouldBe(Now);
    }

    [Fact]
    public void UpdateDetails_AuditsEachChangedField()
    {
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));

        user.UpdateDetails("Sam Patel-Jones", "07845796825", UserId, Now);

        user.UserAudits.Select(Summary)
            .ShouldBe([
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.FullName,
                    "Sam Patel",
                    "Sam Patel-Jones",
                    UserId
                ),
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.WorkTelephone,
                    "07845796824",
                    "07845796825",
                    UserId
                ),
            ]);
    }

    [Fact]
    public void UpdateDetails_OnlyNameChanged_AuditsOnlyTheName()
    {
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));

        user.UpdateDetails("Sam Patel-Jones", "07845796824", UserId, Now);

        user.UserAudits.ShouldHaveSingleItem().FieldPath.ShouldBe(UserAuditFieldPaths.FullName);
    }

    [Fact]
    public void UpdateDetails_NothingChanged_AddsNoAudit()
    {
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));

        user.UpdateDetails("Sam Patel", "07845796824", UserId, Now);

        user.UserAudits.ShouldBeEmpty();
    }

    [Fact]
    public void CompletePendingEmail_AuditsTheNewEmailAsTheUser()
    {
        User user = UserWith(Membership(42, UserOrgMembershipStatus.Active));
        user.UpdateEmail("sam.patel@acmepharma.example", "verification-token", Now);
        user.TryMarkPendingEmailAsVerified("verification-token", Now, Timeout).ShouldBeSuccess();

        user.CompletePendingEmail(Now, Timeout).ShouldBeSuccess();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    null,
                    IamEventType.FieldUpdated,
                    UserAuditFieldPaths.WorkEmail,
                    "sam.patel@acme.example",
                    "sam.patel@acmepharma.example",
                    UserId
                )
            );
    }

    [Fact]
    public void ChangeRole_AuditsTheRoleChange()
    {
        UserOrgMembership membership = Membership(42, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.ChangeRole(UserRole.Champion, ChampionId, Now);

        membership.UserRole.ShouldBe(UserRole.Champion);
        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    42,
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
        UserOrgMembership membership = Membership(42, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.ChangeRole(UserRole.Standard, ChampionId, Now);

        user.UserAudits.ShouldBeEmpty();
    }

    [Fact]
    public void TryDeactivate_AuditsTheMembershipBeingDisabled()
    {
        UserOrgMembership membership = Membership(42, UserOrgMembershipStatus.Active);
        User user = UserWith(membership);

        membership.TryDeactivate(ChampionId, Now).Success.ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    42,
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
        UserOrgMembership membership = Membership(42, UserOrgMembershipStatus.Deactivated);
        User user = UserWith(membership);

        membership.TryReactivate(ChampionId, Now).Success.ShouldBeTrue();

        Summary(user.UserAudits.ShouldHaveSingleItem())
            .ShouldBe(
                (
                    42,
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
        UserOrgMembership membership = Membership(42, UserOrgMembershipStatus.AwaitingSetup);
        User user = UserWith(membership);

        membership.TryDeactivate(ChampionId, Now).Success.ShouldBeFalse();

        user.UserAudits.ShouldBeEmpty();
    }
}
