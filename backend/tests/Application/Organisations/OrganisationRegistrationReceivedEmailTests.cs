using System.Text.RegularExpressions;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations;

namespace UKPS.Api.Tests.Application.Organisations;

public sealed class OrganisationRegistrationReceivedEmailTests
{
    private const string HelpDeskEmail = "help@example.com";

    private static string Html(string helpDeskEmail = HelpDeskEmail) =>
        new OrganisationRegistrationReceivedEmail().GetHtmlContent(
            new EmailContextData { HelpDeskEmail = helpDeskEmail }
        );

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        new OrganisationRegistrationReceivedEmail().Subject.ShouldBe(
            "UKPS Organisation Registration Request Received"
        );
    }

    [Fact]
    public void GetHtmlContent_ThanksTheChampionAndExplainsWhatHappensNext()
    {
        Html()
            .ShouldContain(
                "<p>Thank you for your request to register for UK PharmaScan. Your request will now be assessed by the relevant approval body. You will be notified of the result of your request.</p>"
            );
    }

    [Fact]
    public void GetHtmlContent_ContainsHelpDeskEmailLink()
    {
        Html()
            .ShouldContain(
                $"""<p>If you have any questions about the organisation registration process, contact the UK PharmaScan helpdesk at <a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>.</p>"""
            );
    }

    [Fact]
    public void GetHtmlContent_WithDifferentHelpDeskEmail_RendersThatEmail()
    {
        const string otherEmail = "other@example.com";

        string html = Html(otherEmail);

        html.ShouldContain($"""<a href="mailto:{otherEmail}">{otherEmail}</a>""");
        html.ShouldNotContain(HelpDeskEmail);
    }

    [Fact]
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        string html = Html();

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldContain("<p>Kind regards,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
        Regex.Count(html, "<p>").ShouldBe(5);
        Regex.Count(html, "</p>").ShouldBe(5);
    }
}
