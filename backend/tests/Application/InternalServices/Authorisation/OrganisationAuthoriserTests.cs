using NSubstitute;
using Shouldly;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.Tests.Utilities.Harnesses;

namespace UKPS.Api.Tests.Application.InternalServices.Authorisation;

public class OrganisationAuthoriserTests
{
    private const int OwnOrganisationId = 1;
    private const int OtherOrganisationId = 2;

    [Theory]
    [InlineData(UserRole.Standard, OwnOrganisationId, true)]
    [InlineData(UserRole.Standard, OtherOrganisationId, false)]
    [InlineData(UserRole.Champion, OwnOrganisationId, true)]
    [InlineData(UserRole.Champion, OtherOrganisationId, false)]
    [InlineData(UserRole.Super, OwnOrganisationId, false)]
    [InlineData(UserRole.Super, OtherOrganisationId, false)]
    public void EditRecordContent_IsOnlyAllowedForStandardAndChampionUsersInTheirOrganisation(
        UserRole role,
        int organisationId,
        bool expected
    )
    {
        CanPerform(role, Operation.EditRecordContent, organisationId).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserRole.Standard, OwnOrganisationId, true)]
    [InlineData(UserRole.Standard, OtherOrganisationId, false)]
    [InlineData(UserRole.Champion, OwnOrganisationId, true)]
    [InlineData(UserRole.Champion, OtherOrganisationId, false)]
    [InlineData(UserRole.Super, OwnOrganisationId, false)]
    [InlineData(UserRole.Super, OtherOrganisationId, false)]
    public void ChangeRecordStatus_IsOnlyAllowedForStandardAndChampionUsersInTheirOrganisation(
        UserRole role,
        int organisationId,
        bool expected
    )
    {
        CanPerform(role, Operation.ChangeRecordStatus, organisationId).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserRole.Standard, OwnOrganisationId, true)]
    [InlineData(UserRole.Standard, OtherOrganisationId, false)]
    [InlineData(UserRole.Champion, OwnOrganisationId, true)]
    [InlineData(UserRole.Champion, OtherOrganisationId, false)]
    [InlineData(UserRole.Super, OwnOrganisationId, false)]
    [InlineData(UserRole.Super, OtherOrganisationId, false)]
    public void CreateRecord_IsOnlyAllowedForStandardAndChampionUsersInTheirOrganisation(
        UserRole role,
        int organisationId,
        bool expected
    )
    {
        CanPerform(role, Operation.CreateRecord, organisationId).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserRole.Standard, OwnOrganisationId, true)]
    [InlineData(UserRole.Standard, OtherOrganisationId, false)]
    [InlineData(UserRole.Champion, OwnOrganisationId, true)]
    [InlineData(UserRole.Champion, OtherOrganisationId, false)]
    [InlineData(UserRole.Super, OwnOrganisationId, false)]
    [InlineData(UserRole.Super, OtherOrganisationId, false)]
    public void DiscardRecord_IsOnlyAllowedForStandardAndChampionUsersInTheirOrganisation(
        UserRole role,
        int organisationId,
        bool expected
    )
    {
        CanPerform(role, Operation.DiscardRecord, organisationId).ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserRole.Standard, OwnOrganisationId, true)]
    [InlineData(UserRole.Standard, OtherOrganisationId, false)]
    [InlineData(UserRole.Champion, OwnOrganisationId, true)]
    [InlineData(UserRole.Champion, OtherOrganisationId, false)]
    [InlineData(UserRole.Super, OwnOrganisationId, false)]
    [InlineData(UserRole.Super, OtherOrganisationId, false)]
    public void ConfirmRecord_IsOnlyAllowedForStandardAndChampionUsersInTheirOrganisation(
        UserRole role,
        int organisationId,
        bool expected
    )
    {
        CanPerform(role, Operation.ConfirmRecord, organisationId).ShouldBe(expected);
    }

    // Operation is internal, so the cases pass its value; xUnit test methods must be public.
    [Theory]
    [InlineData((int)Operation.Read)]
    [InlineData((int)Operation.Update)]
    public void SuperUser_KeepsEveryOtherOperationOnAnyOrganisation(int operation)
    {
        CanPerform(UserRole.Super, (Operation)operation, OtherOrganisationId).ShouldBeTrue();
    }

    // Champions would otherwise get every operation on their own organisation, so horizon
    // scanners (of any role) are denied the record write operations explicitly.
    [Theory]
    [InlineData(UserRole.Standard, (int)Operation.CreateRecord)]
    [InlineData(UserRole.Standard, (int)Operation.EditRecordContent)]
    [InlineData(UserRole.Standard, (int)Operation.ChangeRecordStatus)]
    [InlineData(UserRole.Standard, (int)Operation.DiscardRecord)]
    [InlineData(UserRole.Standard, (int)Operation.ConfirmRecord)]
    [InlineData(UserRole.Champion, (int)Operation.CreateRecord)]
    [InlineData(UserRole.Champion, (int)Operation.EditRecordContent)]
    [InlineData(UserRole.Champion, (int)Operation.ChangeRecordStatus)]
    [InlineData(UserRole.Champion, (int)Operation.DiscardRecord)]
    [InlineData(UserRole.Champion, (int)Operation.ConfirmRecord)]
    public void HorizonScanner_IsDeniedEveryRecordWriteOperationInTheirOwnOrganisation(
        UserRole role,
        int operation
    )
    {
        CanPerform(role, (Operation)operation, OwnOrganisationId, OrganisationType.HorizonScanning)
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData((int)Operation.Read, OwnOrganisationId, true)]
    [InlineData((int)Operation.Read, OtherOrganisationId, false)]
    [InlineData((int)Operation.Update, OwnOrganisationId, true)]
    [InlineData((int)Operation.Update, OtherOrganisationId, false)]
    public void HorizonScannerChampion_KeepsReadAndUpdateOnTheirOwnOrganisationOnly(
        int operation,
        int organisationId,
        bool expected
    )
    {
        CanPerform(
                UserRole.Champion,
                (Operation)operation,
                organisationId,
                OrganisationType.HorizonScanning
            )
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Super)]
    public void ViewAllRecords_IsAllowedOnAnyOrganisationForHorizonScanners(UserRole role)
    {
        CanPerform(
                role,
                Operation.ViewAllRecords,
                OtherOrganisationId,
                OrganisationType.HorizonScanning
            )
            .ShouldBeTrue();
    }

    // Champion and Super users get the widest access to their own or every organisation, so
    // these are the roles that could reach ViewAllRecords by mistake.
    [Theory]
    [InlineData(OrganisationType.PharmaCompany, UserRole.Champion)]
    [InlineData(OrganisationType.PharmaCompany, UserRole.Super)]
    [InlineData(OrganisationType.Strategic, UserRole.Champion)]
    [InlineData(OrganisationType.Strategic, UserRole.Super)]
    [InlineData(OrganisationType.Internal, UserRole.Champion)]
    [InlineData(OrganisationType.Internal, UserRole.Super)]
    public void ViewAllRecords_IsDeniedOutsideHorizonScanningOrganisations(
        OrganisationType organisationType,
        UserRole role
    )
    {
        CanPerform(role, Operation.ViewAllRecords, OtherOrganisationId, organisationType)
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData(UserRole.Standard)]
    [InlineData(UserRole.Champion)]
    [InlineData(UserRole.Super)]
    public void ManageWatchlist_IsAllowedForHorizonScanners(UserRole role)
    {
        CanPerform(
                role,
                Operation.ManageWatchlist,
                OwnOrganisationId,
                OrganisationType.HorizonScanning
            )
            .ShouldBeTrue();
    }

    // Champion and Super users get the widest access to their own or every organisation, so
    // these are the roles that could reach ManageWatchlist by mistake.
    [Theory]
    [InlineData(OrganisationType.PharmaCompany, UserRole.Champion)]
    [InlineData(OrganisationType.PharmaCompany, UserRole.Super)]
    [InlineData(OrganisationType.Strategic, UserRole.Champion)]
    [InlineData(OrganisationType.Strategic, UserRole.Super)]
    [InlineData(OrganisationType.Internal, UserRole.Champion)]
    [InlineData(OrganisationType.Internal, UserRole.Super)]
    public void ManageWatchlist_IsDeniedOutsideHorizonScanningOrganisations(
        OrganisationType organisationType,
        UserRole role
    )
    {
        CanPerform(role, Operation.ManageWatchlist, OwnOrganisationId, organisationType)
            .ShouldBeFalse();
    }

    private static bool CanPerform(
        UserRole role,
        Operation operation,
        int organisationId,
        OrganisationType organisationType = OrganisationType.PharmaCompany
    )
    {
        ICurrentUserInfoService currentUserInfoService = Substitute.For<ICurrentUserInfoService>();
        currentUserInfoService
            .GetCurrentUserInfo()
            .Returns(
                AuthorisationTestConstants.DefaultCurrentUser with
                {
                    OrganisationId = OwnOrganisationId,
                    UserRole = role,
                    OrganisationType = organisationType,
                }
            );
        return new OrganisationAuthoriser(currentUserInfoService)
            .GetAuthorisedOrganisations(operation)
            .Contains(organisationId);
    }
}
