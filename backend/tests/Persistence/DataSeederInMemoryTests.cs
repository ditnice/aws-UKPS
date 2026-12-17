using Shouldly;
using UKPS.Api.Persistence.Data.Seeding;
using UKPS.Api.Persistence.Entities.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.WebApi.InternalServices.Authentication;

namespace UKPS.Api.Tests.Persistence;

public sealed class DataSeederInMemoryTests
{
    [Fact]
    public void BuildPayload_WhenGeneratingMemberships_ShouldExcludeRemovedStatus()
    {
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());

        payload.Memberships.ShouldNotBeEmpty();
        payload.Memberships.ShouldNotContain(m => m.Status == UserOrgMembershipStatus.Removed);
    }

    [Fact]
    public void BuildPayload_WhenSeedUsersJsonIsEmpty_ShouldKeepGeneratedSeedData()
    {
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());

        // 53 synthetic, the three approval bodies and 14 new registrations
        payload.Organisations.Count.ShouldBe(70);
        payload.Users.Count.ShouldBe(896);
        payload.Memberships.Count.ShouldBe(905); // Plus the three dev users and six E2E subjects
        payload.Records.Count.ShouldBe(586); // 500 synthetic records and 86 discarded ones
    }

    [Theory]
    [InlineData(UserRole.Super)]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Standard)]
    public void BuildPayload_ShouldSeedAnActiveDevUserForEachRoleInTheFirstOrganisation(
        UserRole role
    )
    {
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());
        DevAuthenticationUser devUser = DevAuthenticationClaims.RoleUsers[role];

        UserOrgMembership membership = payload
            .Memberships.Where(m => m.User?.CognitoUsername == devUser.CognitoUsername)
            .ShouldHaveSingleItem();
        membership.User.ShouldNotBeNull().WorkEmail.ShouldBe(devUser.Email);
        membership.UserRole.ShouldBe(role);
        membership.Status.ShouldBe(UserOrgMembershipStatus.Active);
        membership.Organisation.ShouldBeSameAs(
            payload.Organisations.ElementAt(devUser.OrganisationId - 1)
        );
    }

    [Fact]
    public void BuildPayload_ShouldSeedReadOnlyAccessControlSubjects()
    {
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());
        UserOrgMembership foreignUser = payload
            .Memberships.Where(m =>
                string.Equals(
                    m.User?.WorkEmail,
                    E2eSubjectUsers.ForeignUserEmail,
                    StringComparison.Ordinal
                )
            )
            .ShouldHaveSingleItem();
        foreignUser.Organisation.ShouldBeSameAs(
            payload.Organisations.ElementAt(DevAuthenticationClaims.DefaultOrganisationId - 1)
        );
        foreignUser.UserRole.ShouldBe(UserRole.Standard);
        foreignUser.Status.ShouldBe(UserOrgMembershipStatus.Active);

        UserRegistrationRequest request = payload.RegistrationRequests.ShouldHaveSingleItem();
        request.WorkEmail.ShouldBe(E2eSubjectUsers.RegistrationRequestEmail);
        request.Organisation.ShouldBeSameAs(
            payload.Organisations.ElementAt(E2eSubjectUsers.OrganisationId - 1)
        );
        request.GetState().ShouldBe(UserRegistrationRequest.State.Pending);
    }

    [Fact]
    public void BuildPayload_ShouldSeedTheE2eSubjectsInTheDevChampionsOrganisation()
    {
        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(new SeedingOptions());
        Organisation championOrganisation = payload.Organisations.ElementAt(
            DevAuthenticationClaims.RoleUsers[UserRole.Champion].OrganisationId - 1
        );

        championOrganisation.OrganisationType.ShouldBe(OrganisationType.PharmaCompany);
        foreach (E2eSubjectUsers.Subject subject in E2eSubjectUsers.All)
        {
            UserOrgMembership membership = payload
                .Memberships.Where(m =>
                    string.Equals(m.User?.WorkEmail, subject.Email, StringComparison.Ordinal)
                )
                .ShouldHaveSingleItem();
            membership.Organisation.ShouldBeSameAs(championOrganisation);
            membership.UserRole.ShouldBe(subject.Role);
            membership.Status.ShouldBe(subject.Status);
        }
    }

    [Fact]
    public void BuildPayload_WhenSeedUsersJsonHasSuperUser_ShouldAddSuperUserToInternalOrganisation()
    {
        const string email = "bootstrap.user@example.com";
        const string cognitoUsername = "00000000-0000-0000-0000-000000000001";
        SeedingOptions configuration = new()
        {
            SeedUsersJson = """
                [
                  {
                    "fullName": "Bootstrap User",
                    "email": "bootstrap.user@example.com",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000001",
                    "role": "Super"
                  }
                ]
                """,
        };

        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(configuration);

        User user = payload.Users.Single(u =>
            string.Equals(u.WorkEmail, email, StringComparison.Ordinal)
        );
        user.FullName.ShouldBe("Bootstrap User");
        user.CognitoUsername.ShouldBe(CognitoUsername.Parse(cognitoUsername));
        user.UserType.ShouldBe(UserType.ItAdmin);
        payload.Organisations.First().OrganisationType.ShouldBe(OrganisationType.Internal);
        payload.Organisations.First().Status.ShouldBe(UserOrgStatus.Active);

        UserOrgMembership membership = payload.Memberships.Single(m =>
            ReferenceEquals(m.User, user)
        );
        membership.Organisation.ShouldBeSameAs(payload.Organisations.First());
        membership.UserRole.ShouldBe(UserRole.Super);
        membership.Status.ShouldBe(UserOrgMembershipStatus.Active);
    }

    [Fact]
    public void BuildPayload_WhenSuperUserMatchesGeneratedEmail_ShouldTakeOverEmailFromGeneratedUser()
    {
        SeedingDataPayload generatedPayload = DataSeederInMemory.BuildPayload(new SeedingOptions());
        string generatedEmail = generatedPayload.Users.First().WorkEmail;
        const string cognitoUsername = "00000000-0000-0000-0000-000000000002";
        SeedingOptions configuration = new()
        {
            SeedUsersJson = $$"""
                [
                  {
                    "fullName": "Configured User",
                    "email": "{{generatedEmail}}",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000002",
                    "role": "Super"
                  }
                ]
                """,
        };

        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(configuration);

        User user = payload.Users.Single(u =>
            string.Equals(u.WorkEmail, generatedEmail, StringComparison.Ordinal)
        );
        user.FullName.ShouldBe("Configured User");
        user.CognitoUsername.ShouldBe(CognitoUsername.Parse(cognitoUsername));
        payload.Users.Select(u => u.WorkEmail).ShouldBeUnique();
        payload.Memberships.Count(m => ReferenceEquals(m.User, user)).ShouldBe(1);
        payload
            .Memberships.Single(m => ReferenceEquals(m.User, user))
            .UserRole.ShouldBe(UserRole.Super);
    }

    [Theory]
    [InlineData("Standard", UserRole.Standard)]
    [InlineData("champion", UserRole.Champion)]
    public void BuildPayload_WhenSeedUsersJsonHasNonSuperRole_ShouldAddPharmaUserToFourPharmaOrganisationsAndTheApprovalBodies(
        string role,
        UserRole expectedRole
    )
    {
        const string email = "seeded.user@example.com";
        SeedingOptions configuration = new()
        {
            SeedUsersJson = $$"""
                [
                  {
                    "fullName": "Seeded User",
                    "email": "{{email}}",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000003",
                    "role": "{{role}}"
                  }
                ]
                """,
        };

        SeedingDataPayload payload = DataSeederInMemory.BuildPayload(configuration);

        User user = payload.Users.Single(u =>
            string.Equals(u.WorkEmail, email, StringComparison.Ordinal)
        );
        user.UserType.ShouldBe(UserType.PharmaUser);

        Organisation[] expectedOrganisations = payload
            .Organisations.Where(o => o.OrganisationType == OrganisationType.PharmaCompany)
            .Take(DataSeederInMemory.NonSuperUserOrganisationCount)
            .ToArray();
        expectedOrganisations.Length.ShouldBe(4);
        expectedOrganisations.ShouldAllBe(o => o.Status == UserOrgStatus.Active);
        Organisation[] approvalBodies =
        [
            .. payload.Organisations.Where(o => o.ApprovalBody is not null),
        ];
        approvalBodies
            .Select(o => o.ApprovalBody)
            .ShouldBe([ApprovalBody.Nice, ApprovalBody.Jcvi, ApprovalBody.Abpi]);

        UserOrgMembership[] memberships = payload
            .Memberships.Where(m => ReferenceEquals(m.User, user))
            .ToArray();
        memberships
            .Select(m => m.Organisation)
            .ShouldBe([.. expectedOrganisations, .. approvalBodies]);
        foreach (UserOrgMembership membership in memberships)
        {
            membership.UserRole.ShouldBe(expectedRole);
            membership.Status.ShouldBe(UserOrgMembershipStatus.Active);
        }
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("1")]
    [InlineData("")]
    public void BuildPayload_WhenSeedUsersJsonHasInvalidRole_ShouldThrow(string role)
    {
        SeedingOptions configuration = new()
        {
            SeedUsersJson = $$"""
                [
                  {
                    "fullName": "Seeded User",
                    "email": "seeded.user@example.com",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000003",
                    "role": "{{role}}"
                  }
                ]
                """,
        };

        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() =>
            DataSeederInMemory.BuildPayload(configuration)
        );
        exception.Message.ShouldContain("must include a valid role");
    }

    [Fact]
    public void BuildPayload_WhenSeedUsersJsonHasDuplicateEmails_ShouldThrow()
    {
        SeedingOptions configuration = new()
        {
            SeedUsersJson = """
                [
                  {
                    "fullName": "Bootstrap User One",
                    "email": "bootstrap.user@example.com",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000001",
                    "role": "Super"
                  },
                  {
                    "fullName": "Bootstrap User Two",
                    "email": "BOOTSTRAP.USER@example.com",
                    "cognitoUsername": "00000000-0000-0000-0000-000000000002",
                    "role": "Super"
                  }
                ]
                """,
        };

        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() =>
            DataSeederInMemory.BuildPayload(configuration)
        );
        exception.Message.ShouldContain("duplicate emails");
    }

    [Fact]
    public void BuildPayload_WhenSeedUsersJsonIsInvalidJson_ShouldThrow()
    {
        SeedingOptions configuration = new() { SeedUsersJson = "not-json" };

        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() =>
            DataSeederInMemory.BuildPayload(configuration)
        );
        exception.Message.ShouldBe("Seeding users must be a valid JSON array.");
    }
}
