using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Organisations;

public sealed class OrganisationRegistrationRejectedEmailTests
{
    private const string HelpDeskEmail = "help@example.com";

    private static string Html() =>
        new OrganisationRegistrationRejectedEmail().GetHtmlContent(
            new EmailContextData { HelpDeskEmail = HelpDeskEmail }
        );

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        new OrganisationRegistrationRejectedEmail().Subject.ShouldBe(
            "UKPS Organisation Registration Request Rejected"
        );
    }

    [Fact]
    public void Template_IsTheAgreedTemplate()
    {
        new OrganisationRegistrationRejectedEmail().Template.ShouldBe(
            EmailTemplateType.OrganisationApplicationRejected
        );
    }

    [Fact]
    public void GetHtmlContent_SaysTheRegistrationCannotBeAccepted()
    {
        Html()
            .ShouldContain(
                "<p>Thank you for your request to register for UK PharmaScan. This email is to confirm that unfortunately your registration cannot be accepted at this time.</p>"
            );
    }

    [Fact]
    public void GetHtmlContent_ListsEachApprovalBodyToContact()
    {
        string html = Html();

        html.ShouldContain(
            "<li>Association of the British Pharmaceutical Industry (ABPI) for pharmaceutical companies</li>"
        );
        html.ShouldContain(
            "<li>National Institute for Health and Care Excellence (NICE) for national horizon scanners and NHS users</li>"
        );
        html.ShouldContain(
            "<li>Joint Committee on Vaccination and Immunisation (JCVI) for preventative vaccine organisations</li>"
        );
    }

    [Fact]
    public void GetHtmlContent_ContainsHelpDeskEmailLink()
    {
        Html()
            .ShouldContain(
                $"""<p>If you have any questions about this decision please contact UK PharmaScan helpdesk at <a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>.</p>"""
            );
    }

    [Fact]
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        string html = Html();

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
    }
}
