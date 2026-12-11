using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Shouldly;
using UKPS.Api.Application.Authentication.SecurityNotification;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Configurations.Email;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.InternalServices.Communication;

public class EmailTemplateCatalogueTests
{
    public static TheoryData<string> EmailTypeNames =>
        new(
            typeof(IEmail)
                .GetCustomAttributes<JsonDerivedTypeAttribute>()
                .Select(a => a.DerivedType)
                .Where(t => t != typeof(SecurityNotificationEmail))
                .Select(t => t.FullName!)
        );

    // Audits reference these ids, so existing templates must keep theirs. Add new templates to the
    // end of the enum and this list. Archive a template that is no longer sent instead of removing it.
    private static readonly Dictionary<int, string> PublishedTemplateIds = new()
    {
        [1] = "OrganisationApplicationSubmitted",
        [2] = "OrganisationApplicationApproved",
        [3] = "OrganisationApplicationRejected",
        [4] = "OrganisationAwaitingApproval",
        [5] = "PreRegistrationOrganisationTypeChanged",
        [6] = "PostRegistrationOrganisationTypeChanged",
        [7] = "SignUserAgreement",
        [8] = "OrganisationAccessRemoved",
        [9] = "OrganisationAccessReinstated",
        [10] = "ChampionNotifiedUserAgreementShared",
        [11] = "UserAgreementSigned",
        [12] = "ChampionAccountSetup",
        [13] = "AccountSetupInvitedByChampion",
        [14] = "AccountSetupApprovedByChampion",
        [15] = "AccessRequestSubmitted",
        [16] = "UserRegistrationRejected",
        [17] = "ChampionRoleGranted",
        [18] = "ChampionRoleRevoked",
        [19] = "AccountActivated",
        [20] = "AccountDeactivated",
        [21] = "AccountReactivated",
        [22] = "AccountRemoved",
        [23] = "AddedToOrganisationInvitedByChampion",
        [24] = "AddedToOrganisationApprovedByChampion",
        [25] = "RecordArchivalWarning90Days",
        [26] = "RecordArchivalWarningInactivity",
        [27] = "RecordArchived",
        [28] = "RecordDiscarded",
        [29] = "RecordDiscardedWarning",
        [30] = "RecordOnHold",
        [31] = "RecordOnHoldReminder",
        [32] = "RecordConfirmedAsCurrent",
        [33] = "RecordUpdateReminder",
        [34] = "VaccineRecordUpdateReminder",
        [35] = "RecordSubmitted",
        [36] = "RecordApproved",
        [37] = "RecordRejected",
        [38] = "RecordApprovedWithChanges",
        [39] = "ServiceReadinessMandatory",
        [40] = "ConfirmEmailChange",
        [41] = "EmailChanged",
        [42] = "PasswordChanged",
        [43] = "PasswordReset",
        [44] = "MfaAdded",
        [45] = "MfaRecovery",
        [46] = "MfaUpdated",
        [47] = "PhoneNumberChanged",
        [48] = "CompanyCodeUpdated",
    };

    [Fact]
    public void TemplateIds_AreNeverRenumberedOrRemoved()
    {
        Enum.GetValues<EmailTemplateType>()
            .ToDictionary(t => (int)t, t => t.ToString())
            .ShouldBe(PublishedTemplateIds, ignoreOrder: true);
    }

    [Fact]
    public void Catalogue_HasOneEntryPerTemplateType()
    {
        EmailTemplateCatalogue
            .Entries.Select(e => e.Type)
            .ShouldBe(Enum.GetValues<EmailTemplateType>(), ignoreOrder: true);
    }

    // Templates only depend on constant data, so an uninitialised instance is enough.
    [Theory]
    [MemberData(nameof(EmailTypeNames))]
    public void Email_UsesATemplateThatIsNotArchived(string typeName)
    {
        Type type = typeof(IEmail).Assembly.GetType(typeName, throwOnError: true)!;
        var email = (IEmail)RuntimeHelpers.GetUninitializedObject(type);

        AssertTemplateIsNotArchived(email);
    }

    [Theory]
    [InlineData(ChangedUserData.Password)]
    [InlineData(ChangedUserData.Email)]
    [InlineData(ChangedUserData.AuthenticatorApp)]
    [InlineData(ChangedUserData.PhoneNumber)]
    public void SecurityNotificationEmail_UsesATemplateThatIsNotArchived(
        ChangedUserData changedValue
    )
    {
        AssertTemplateIsNotArchived(new SecurityNotificationEmail { ChangedValue = changedValue });
    }

    [Fact]
    public void SecurityNotificationEmail_HasATemplateForEveryChangedValue()
    {
        Enum.GetValues<ChangedUserData>()
            .Select(v => new SecurityNotificationEmail { ChangedValue = v }.Template)
            .ShouldBeUnique();
    }

    private static void AssertTemplateIsNotArchived(IEmail email)
    {
        EmailTemplateCatalogue.Entry entry = EmailTemplateCatalogue.Entries.Single(e =>
            e.Type == email.Template
        );
        entry.IsArchived.ShouldBeFalse();
    }
}
