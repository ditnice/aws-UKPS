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
        [10] = "UserAgreementSigned",
        [11] = "ChampionAccountSetup",
        [12] = "AccountSetupInvitedByChampion",
        [13] = "AccountSetupApprovedByChampion",
        [14] = "AccessRequestSubmitted",
        [15] = "UserRegistrationRejected",
        [16] = "ChampionRoleGranted",
        [17] = "ChampionRoleRevoked",
        [18] = "AccountActivated",
        [19] = "AccountDeactivated",
        [20] = "AccountReactivated",
        [21] = "AccountRemoved",
        [22] = "AddedToOrganisationInvitedByChampion",
        [23] = "AddedToOrganisationApprovedByChampion",
        [24] = "RecordArchivalWarning90Days",
        [25] = "RecordArchivalWarningInactivity",
        [26] = "RecordArchived",
        [27] = "RecordDiscarded",
        [28] = "RecordDiscardedWarning",
        [29] = "RecordOnHold",
        [30] = "RecordOnHoldReminder",
        [31] = "RecordConfirmedAsCurrent",
        [32] = "RecordUpdateReminder",
        [33] = "VaccineRecordUpdateReminder",
        [34] = "RecordSubmitted",
        [35] = "RecordApproved",
        [36] = "RecordRejected",
        [37] = "RecordApprovedWithChanges",
        [38] = "ServiceReadinessMandatory",
        [39] = "ConfirmEmailChange",
        [40] = "EmailChanged",
        [41] = "PasswordChanged",
        [42] = "PasswordReset",
        [43] = "MfaAdded",
        [44] = "MfaRecovery",
        [45] = "MfaUpdated",
        [46] = "PhoneNumberChanged",
        [47] = "CompanyCodeUpdated",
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

    // An unregistered email throws when QueuedEmailService serialises it.
    [Fact]
    public void EveryEmail_IsRegisteredForSerialisation()
    {
        IEnumerable<Type> emailTypes = typeof(IEmail)
            .Assembly.GetTypes()
            .Where(t =>
                t is { IsClass: true, IsAbstract: false } && t.IsAssignableTo(typeof(IEmail))
            );

        typeof(IEmail)
            .GetCustomAttributes<JsonDerivedTypeAttribute>()
            .Select(a => a.DerivedType)
            .ShouldBe(emailTypes, ignoreOrder: true);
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
