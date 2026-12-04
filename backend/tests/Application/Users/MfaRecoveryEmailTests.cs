using System.Text.RegularExpressions;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Users;

namespace UKPS.Api.Tests.Application.Users;

public sealed class MfaRecoveryEmailTests
{
    private const string HelpDeskEmail = "help@example.com";
    private const string HelpDeskLink = $"""<a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>""";
    private const string SignInLink = "https://example.com/auth/sign-in";

    private static EmailContextData CreateContextData() => new() { HelpDeskEmail = HelpDeskEmail };

    private static MfaRecoveryEmail CreateEmail() => new() { SignInLink = new Uri(SignInLink) };

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        CreateEmail().Subject.ShouldBe("Reset your UK PharmaScan authenticator");
    }

    [Fact]
    public void GetHtmlContent_ContainsSignInLink()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        html.ShouldContain($"""<p><a href="{SignInLink}">Set up authenticator</a></p>""");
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
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldContain("<p>Kind regards,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
    }

    [Fact]
    public void GetHtmlContent_ReturnsSevenParagraphs()
    {
        var html = CreateEmail().GetHtmlContent(CreateContextData());

        Regex.Count(html, "<p>").ShouldBe(7);
        Regex.Count(html, "</p>").ShouldBe(7);
    }
}
