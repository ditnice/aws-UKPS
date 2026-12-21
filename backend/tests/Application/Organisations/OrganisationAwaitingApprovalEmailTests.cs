using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Organisations;

public sealed class OrganisationAwaitingApprovalEmailTests
{
    private static string Html() =>
        new OrganisationAwaitingApprovalEmail().GetHtmlContent(
            new EmailContextData { HelpDeskEmail = "help@example.com" }
        );

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        new OrganisationAwaitingApprovalEmail().Subject.ShouldBe(
            "UKPS Organisation Awaiting Approval"
        );
    }

    [Fact]
    public void Template_IsTheAgreedTemplate()
    {
        new OrganisationAwaitingApprovalEmail().Template.ShouldBe(
            EmailTemplateType.OrganisationAwaitingApproval
        );
    }

    [Fact]
    public void GetHtmlContent_AsksTheBodyToReviewTheRequest()
    {
        Html()
            .ShouldContain(
                "<p>An organisation has requested access to UK PharmaScan. You can sign in to the service to review and respond to this request.</p>"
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
