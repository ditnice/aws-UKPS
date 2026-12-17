using Shouldly;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence.Data.Seeding;
using UKPS.Api.Persistence.Data.Seeding.Onboarding;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Persistence;

public sealed class OnboardingSeedTests
{
    private static readonly Lazy<SeedingDataPayload> _payload = new(() =>
        DataSeederInMemory.BuildPayload(new SeedingOptions())
    );

    private static SeedingDataPayload Payload => _payload.Value;
    private static OnboardingSeed Onboarding => Payload.Onboarding;

    private static Organisation[] Registered =>
        [
            .. Payload.Organisations.Where(o =>
                o.OrganisationType != OrganisationType.Internal && o.ApprovalBody is null
            ),
        ];

    [Fact]
    public void Organisations_ThatWereOnboarded_ShouldEachHaveAnApprovedLatestRequest()
    {
        Organisation[] onboarded =
        [
            .. Registered.Where(o => o.Status is UserOrgStatus.Active or UserOrgStatus.Removed),
        ];

        onboarded.Length.ShouldBe(52);
        onboarded.Count(o => o.Status == UserOrgStatus.Removed).ShouldBe(1);
        foreach (Organisation organisation in onboarded)
        {
            Latest(organisation).Status.ShouldBe(RegistrationRequestStatus.Approved);
        }
    }

    [Fact]
    public void Organisations_ThatAreNotActive_ShouldBeAtEachStageBeforeIt()
    {
        Organisation[] notActive =
        [
            .. Registered.Where(o =>
                o.Status is not (UserOrgStatus.Active or UserOrgStatus.Removed)
            ),
        ];

        notActive.Length.ShouldBeGreaterThanOrEqualTo(10);
        notActive
            .Select(o => o.Status)
            .Distinct()
            .ShouldBe(
                [
                    UserOrgStatus.RequestedAccess,
                    UserOrgStatus.Rejected,
                    UserOrgStatus.ApprovedPendingSignature,
                    UserOrgStatus.AwaitingSetup,
                ],
                ignoreOrder: true
            );
        Payload.Memberships.ShouldNotContain(m => notActive.Contains(m.Organisation!));
        Payload.Records.ShouldNotContain(r => notActive.Contains(r.Organisation!));
    }

    [Fact]
    public void Requests_ShouldHaveOneLatestPerOrganisationThatHoldsItsScope()
    {
        foreach (Organisation organisation in Registered)
        {
            OrganisationRegistrationRequest[] requests = RequestsOf(organisation);
            requests.ShouldNotBeEmpty();
            requests.SkipLast(1).ShouldAllBe(r => r.Status == RegistrationRequestStatus.Superseded);
            OrganisationRegistrationRequest latest = requests[^1];
            latest.Status.ShouldNotBe(RegistrationRequestStatus.Superseded);
            if (organisation.Status != UserOrgStatus.Active)
            {
                (latest.OrganisationType, latest.AllowedPharmaceuticalEntity).ShouldBe(
                    (organisation.OrganisationType, organisation.AllowedPharmaceuticalEntity)
                );
            }
            requests[0].CreatedAt.ShouldBe(organisation.CreatedAt);
        }
    }

    [Fact]
    public void Audits_ShouldStartWithCreationAndChainEachStatusToTheOrganisations()
    {
        foreach (Organisation organisation in Registered)
        {
            OrganisationAudit[] audits = AuditsOf(organisation);
            audits[0].EventType.ShouldBe(IamEventType.Created);
            audits[0].UpdatedAt.ShouldBe(organisation.CreatedAt);
            audits.Select(a => a.UpdatedAt).ShouldBeInOrder();

            string status = nameof(UserOrgStatus.RequestedAccess);
            foreach (
                OrganisationAudit audit in audits.Where(a =>
                    string.Equals(
                        a.FieldPath,
                        OrganisationAuditFieldPaths.Status,
                        StringComparison.Ordinal
                    )
                )
            )
            {
                audit.OldValue.ShouldBe(status, organisation.OrganisationName);
                status = audit.NewValue!;
            }
            status.ShouldBe(organisation.Status.ToString(), organisation.OrganisationName);
        }
    }

    [Fact]
    public void Audits_ShouldChainEachScopeToTheOrganisations()
    {
        foreach (Organisation organisation in Registered)
        {
            OrganisationAudit[] scopeChanges =
            [
                .. AuditsOf(organisation)
                    .Where(a =>
                        string.Equals(
                            a.FieldPath,
                            OrganisationAuditFieldPaths.Scope,
                            StringComparison.Ordinal
                        )
                    ),
            ];
            if (scopeChanges.Length == 0)
            {
                continue;
            }
            scopeChanges[^1]
                .NewValue.ShouldBe(
                    OrganisationRegistrationTypeMapping
                        .FromOrganisation(
                            organisation.OrganisationType,
                            organisation.AllowedPharmaceuticalEntity
                        )
                        .ToString()
                );
        }
    }

    [Fact]
    public void Decisions_ShouldBeMadeByMembersOfTheBodyThatCouldMakeThem()
    {
        ILookup<ApprovalBody, User> members = Payload
            .Memberships.Where(m =>
                m.Organisation!.ApprovalBody is not null
                && m.Status == UserOrgMembershipStatus.Active
            )
            .ToLookup(m => m.Organisation!.ApprovalBody!.Value, m => m.User!);

        foreach (OrganisationRegistrationRequest request in Onboarding.Requests)
        {
            if (request.ApprovedByApprovalBody is { } approvedBy)
            {
                members[approvedBy].ShouldContain(request.ApprovedByUser!);
                request.ApprovedByUser!.CreatedAt.ShouldBeLessThanOrEqualTo(
                    request.ApprovedAt!.Value
                );
                request.ApprovedAt.Value.ShouldBeGreaterThan(
                    request.RejectedAt ?? request.CreatedAt
                );
            }
            if (request.RejectedByApprovalBody is { } rejectedBy)
            {
                members[rejectedBy].ShouldContain(request.RejectedByUser!);
                request.RejectedByUser!.CreatedAt.ShouldBeLessThanOrEqualTo(
                    request.RejectedAt!.Value
                );
            }
        }
    }

    [Fact]
    public void Champions_ShouldBeInvitedFromTheRequestWhenTheAgreementIsSigned()
    {
        foreach (
            Organisation organisation in Registered.Where(o =>
                o.Status
                    is UserOrgStatus.AwaitingSetup
                        or UserOrgStatus.Active
                        or UserOrgStatus.Removed
            )
        )
        {
            OrganisationRegistrationRequest latest = Latest(organisation);
            User champion = latest.ResultingChampionUser.ShouldNotBeNull();
            (champion.FullName, champion.WorkEmail, champion.WorkTelephone).ShouldBe(
                (latest.ChampionFullName, latest.ChampionEmail, latest.ChampionTelephone)
            );
            TermsAcceptance signed = Onboarding
                .Agreements.Where(a => a.Organisation == organisation)
                .Single(a => a.Status == TermsAcceptanceStatus.Signed);
            signed.RegistrationRequest.ShouldBeSameAs(latest);
            signed.SignedAt.ShouldBe(champion.CreatedAt);
            signed.SignedAt!.Value.ShouldBeLessThanOrEqualTo(signed.LinkExpiresAt);

            UserOrgMembership membership = Payload
                .Memberships.Concat(Onboarding.Memberships)
                .Single(m => m.User == champion);
            membership.UserRole.ShouldBe(UserRole.Champion);
            membership.Status.ShouldBe(
                organisation.Status == UserOrgStatus.AwaitingSetup
                    ? UserOrgMembershipStatus.AwaitingSetup
                    : UserOrgMembershipStatus.Active
            );
            Payload
                .Memberships.Where(m => m.Organisation == organisation && m.User != champion)
                .ShouldAllBe(m => m.CreatedAt > champion.CreatedAt);
        }
    }

    [Fact]
    public void Users_ShouldHaveUniqueEmailsIncludingInvitedChampions()
    {
        Payload
            .Users.Concat(Onboarding.Users)
            .Select(u => u.WorkEmail)
            .ShouldBeUnique(StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Onboarding_ShouldIncludeEachLongerRoute()
    {
        Onboarding.Requests.ShouldContain(r => r.Status == RegistrationRequestStatus.Superseded);
        Onboarding.Requests.ShouldContain(r =>
            r.Status == RegistrationRequestStatus.Approved && r.RejectedAt != null
        );
        Onboarding.Agreements.ShouldContain(a => a.Status == TermsAcceptanceStatus.Expired);
        Onboarding
            .Audits.Select(a => a.EventType)
            .Distinct()
            .ShouldBe(
                [
                    IamEventType.Created,
                    IamEventType.StatusChanged,
                    IamEventType.FieldUpdated,
                    IamEventType.RegistrationApproved,
                    IamEventType.RegistrationRejected,
                    IamEventType.RejectionOverturned,
                    IamEventType.ScopeChanged,
                    IamEventType.TermsRequested,
                    IamEventType.TermsSigned,
                    IamEventType.AccessRevoked,
                    IamEventType.AccessRestored,
                ],
                ignoreOrder: true
            );
        // A request's scope changes until it is approved; an active organisation's has no request.
        Onboarding
            .Audits.Where(a => a.EventType == IamEventType.ScopeChanged)
            .Select(a => a.RegistrationRequest?.Status)
            .Distinct()
            .ShouldBe(
                [RegistrationRequestStatus.Pending, RegistrationRequestStatus.Approved, null],
                ignoreOrder: true
            );
    }

    private static OrganisationRegistrationRequest[] RequestsOf(Organisation organisation) =>
        [
            .. Onboarding
                .Requests.Where(r => r.Organisation == organisation)
                .OrderBy(r => r.CreatedAt),
        ];

    private static OrganisationRegistrationRequest Latest(Organisation organisation) =>
        RequestsOf(organisation)[^1];

    // Ordered as written, which is chronological.
    private static OrganisationAudit[] AuditsOf(Organisation organisation) =>
        [.. Onboarding.Audits.Where(a => a.Organisation == organisation)];
}
