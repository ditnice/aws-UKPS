namespace UKPS.Api.Persistence.Data.Seeding.Onboarding;

/// <summary>Someone named on a registration: the champion or the signing authority.</summary>
internal sealed record OnboardingPerson(
    string FullName,
    string Email,
    string Telephone,
    string JobTitle
);
