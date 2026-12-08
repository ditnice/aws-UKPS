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

    [Fact]
    public void Catalogue_HasOneEntryPerTemplateType()
    {
        EmailTemplateCatalogue
            .Entries.Select(e => e.Type)
            .ShouldBe(Enum.GetValues<EmailTemplateType>(), ignoreOrder: true);
    }

    [Fact]
    public void Catalogue_ActiveEntriesHaveASubject()
    {
        EmailTemplateCatalogue
            .Entries.Where(e => e.IsActive)
            .ShouldAllBe(e => !string.IsNullOrWhiteSpace(e.Subject));
    }

    // Subjects and templates only depend on constant data, so an uninitialised instance is enough.
    [Theory]
    [MemberData(nameof(EmailTypeNames))]
    public void Email_MatchesAnActiveCatalogueEntry(string typeName)
    {
        Type type = typeof(IEmail).Assembly.GetType(typeName, throwOnError: true)!;
        var email = (IEmail)RuntimeHelpers.GetUninitializedObject(type);

        AssertMatchesCatalogue(email);
    }

    [Theory]
    [InlineData(ChangedUserData.Password)]
    [InlineData(ChangedUserData.Email)]
    [InlineData(ChangedUserData.AuthenticatorApp)]
    [InlineData(ChangedUserData.PhoneNumber)]
    public void SecurityNotificationEmail_MatchesAnActiveCatalogueEntry(
        ChangedUserData changedValue
    )
    {
        AssertMatchesCatalogue(new SecurityNotificationEmail { ChangedValue = changedValue });
    }

    [Fact]
    public void SecurityNotificationEmail_HasATemplateForEveryChangedValue()
    {
        Enum.GetValues<ChangedUserData>()
            .Select(v => new SecurityNotificationEmail { ChangedValue = v }.Template)
            .ShouldBeUnique();
    }

    [Fact]
    public void Catalogue_OnlyMarksSentTemplatesAsActive()
    {
        IEnumerable<EmailTemplateType> sent = typeof(IEmail)
            .GetCustomAttributes<JsonDerivedTypeAttribute>()
            .Select(a => a.DerivedType)
            .Where(t => t != typeof(SecurityNotificationEmail))
            .Select(t => ((IEmail)RuntimeHelpers.GetUninitializedObject(t)).Template)
            .Concat(
                Enum.GetValues<ChangedUserData>()
                    .Select(v => new SecurityNotificationEmail { ChangedValue = v }.Template)
            );

        EmailTemplateCatalogue
            .Entries.Where(e => e.IsActive)
            .Select(e => e.Type)
            .ShouldBe(sent.Distinct(), ignoreOrder: true);
    }

    private static void AssertMatchesCatalogue(IEmail email)
    {
        EmailTemplateCatalogue.Entry entry = EmailTemplateCatalogue.Entries.Single(e =>
            e.Type == email.Template
        );
        entry.IsActive.ShouldBeTrue();
        entry.Subject.ShouldBe(email.Subject);
    }
}
