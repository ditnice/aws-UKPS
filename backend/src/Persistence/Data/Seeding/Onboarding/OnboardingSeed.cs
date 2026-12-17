using UKPS.Api.Persistence.Entities.Identity;

namespace UKPS.Api.Persistence.Data.Seeding.Onboarding;

/// <summary>What onboarding wrote: requests, agreements, audit rows, and invited champions.</summary>
internal sealed record OnboardingSeed(
    IReadOnlyCollection<OrganisationRegistrationRequest> Requests,
    IReadOnlyCollection<TermsAcceptance> Agreements,
    IReadOnlyCollection<OrganisationAudit> Audits,
    IReadOnlyCollection<User> Users,
    IReadOnlyCollection<UserOrgMembership> Memberships
)
{
    public static OnboardingSeed Empty { get; } = new([], [], [], [], []);
}
