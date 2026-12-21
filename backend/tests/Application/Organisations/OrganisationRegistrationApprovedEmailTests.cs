using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Organisations;

public sealed class OrganisationRegistrationApprovedEmailTests
{
    private static string Html() =>
        new OrganisationRegistrationApprovedEmail().GetHtmlContent(
            new EmailContextData { HelpDeskEmail = "help@example.com" }
        );

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        new OrganisationRegistrationApprovedEmail().Subject.ShouldBe(
            "UKPS Organisation Registration Request Approved"
        );
    }

    [Fact]
    public void Template_IsTheAgreedTemplate()
    {
        new OrganisationRegistrationApprovedEmail().Template.ShouldBe(
            EmailTemplateType.OrganisationApplicationApproved
        );
    }

    [Fact]
    public void GetHtmlContent_SaysTheRequestWasApprovedAndWhatHappensNext()
    {
        string html = Html();

        html.ShouldContain(
            "<p>Thank you for your request to register for UK PharmaScan. Your request has been approved and the user agreement has been shared with your organisation's signing authority.</p>"
        );
        html.ShouldContain(
            "<p>You will be notified once your signing authority has signed the user agreement and provided with details on how to set up your account.</p>"
        );
    }

    [Fact]
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        string html = Html();

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldContain("<p>Kind regards,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
    }
}
