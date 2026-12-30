using System.Text.Json;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Authentication;

public sealed class MfaResetRequestEmailTests
{
    private const string HelpDeskEmail = "help@example.com";
    private const string ResetLink = "https://example.com/reset-mfa?token=abc123";

    private static MfaResetRequestEmail CreateEmail() =>
        new() { MfaResetLink = new Uri(ResetLink), ExpiryTimespan = TimeSpan.FromMinutes(30) };

    [Fact]
    public void Email_UsesTheMfaRecoveryTemplateAndExpectedSubject()
    {
        CreateEmail().Template.ShouldBe(EmailTemplateType.MfaRecovery);
        CreateEmail().Subject.ShouldBe("Reset your UK PharmaScan multi-factor authentication");
    }

    [Fact]
    public void GetHtmlContent_ContainsLinkExpiryAndHelpDeskEmail()
    {
        string html = CreateEmail()
            .GetHtmlContent(new EmailContextData { HelpDeskEmail = HelpDeskEmail });

        html.ShouldContain($"""<a href="{ResetLink}">Reset multi-factor authentication</a>""");
        html.ShouldContain("enter your password to continue");
        html.ShouldContain("This link will expire in 30 minutes.");
        html.ShouldContain($"""<a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>""");
    }

    [Fact]
    public void Email_SurvivesTheQueueRoundTrip()
    {
        string json = JsonSerializer.Serialize<IEmail>(CreateEmail());

        JsonSerializer.Deserialize<IEmail>(json).ShouldBe(CreateEmail());
    }
}
