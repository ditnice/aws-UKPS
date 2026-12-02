using System.Text.RegularExpressions;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Users;

namespace UKPS.Api.Tests.Application.Users;

public sealed class EmailChangeVerificationRequestEmailTests
{
    private const string HelpDeskEmail = "help@example.com";
    private const string HelpDeskLink = $"""<a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>""";
    private const string VerificationLink = "https://example.com/verify-email?token=abc123";

    private static EmailContextData CreateContextData(string helpDeskEmail = HelpDeskEmail) =>
        new() { HelpDeskEmail = helpDeskEmail };

    private static EmailChangeVerificationRequestEmail CreateEmail(
        string verificationLink = VerificationLink,
        TimeSpan? expiry = null
    ) =>
        new()
        {
            EmailVerificationLink = new Uri(verificationLink),
            ExpiryTimespan = expiry ?? TimeSpan.FromHours(1),
        };

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        CreateEmail().Subject.ShouldBe("New Email Verification Required");
    }

    [Fact]
    public void GetHtmlContent_ContainsVerificationLink()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        html.ShouldContain($"""<p><a href="{VerificationLink}">Update email</a></p>""");
    }

    [Fact]
    public void GetHtmlContent_WithDifferentVerificationLink_RendersThatLink()
    {
        const string otherLink = "https://other.example.com/verify?token=xyz";

        var html = CreateEmail(verificationLink: otherLink).GetHtmlContent(CreateContextData());

        html.ShouldContain($"""<a href="{otherLink}">Update email</a>""");
        html.ShouldNotContain(VerificationLink);
    }

    [Fact]
    public void GetHtmlContent_ContainsHelpDeskEmailLink()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        html.ShouldContain(
            $"<p>If you have not requested this change then please contact the UK PharmaScan helpdesk by emailing {HelpDeskLink}.</p>"
        );
    }

    [Fact]
    public void GetHtmlContent_WithDifferentHelpDeskEmail_RendersThatEmail()
    {
        const string otherEmail = "other@example.com";

        var html = CreateEmail().GetHtmlContent(CreateContextData(otherEmail));

        html.ShouldContain($"""<a href="mailto:{otherEmail}">{otherEmail}</a>""");
        html.ShouldNotContain(HelpDeskEmail);
    }

    [Fact]
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldContain("<p>Kind regards,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
    }

    [Fact]
    public void GetHtmlContent_ReturnsEightParagraphs()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        Regex.Count(html, "<p>").ShouldBe(8);
        Regex.Count(html, "</p>").ShouldBe(8);
    }

    [Theory]
    [InlineData(1, "1 minute")]
    [InlineData(30, "30 minutes")]
    [InlineData(29.6, "30 minutes")]
    [InlineData(60, "1 hour")]
    [InlineData(90, "90 minutes")]
    [InlineData(120, "2 hours")]
    [InlineData(1440, "24 hours")]
    public void GetHtmlContent_FormatsExpiry(double minutes, string expected)
    {
        var html = CreateEmail(expiry: TimeSpan.FromMinutes(minutes))
            .GetHtmlContent(CreateContextData());

        html.ShouldContain($"<p>This link will expire in {expected}.</p>");
    }
}
