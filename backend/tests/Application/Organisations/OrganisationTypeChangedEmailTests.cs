using System.Text.Json;
using Shouldly;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Tests.Application.Organisations;

public sealed class OrganisationTypeChangedEmailTests
{
    private const string HelpDeskEmail = "help@example.com";

    private static string Html(OrganisationRegistrationType type) =>
        new OrganisationTypeChangedEmail { OrganisationType = type }.GetHtmlContent(
            new EmailContextData { HelpDeskEmail = HelpDeskEmail }
        );

    [Fact]
    public void Subject_ReturnsExpectedSubject()
    {
        new OrganisationTypeChangedEmail
        {
            OrganisationType = OrganisationRegistrationType.HorizonScanning,
        }.Subject.ShouldBe("UKPS Organisation Type Changed");
    }

    [Fact]
    public void Template_IsTheAgreedTemplate()
    {
        new OrganisationTypeChangedEmail
        {
            OrganisationType = OrganisationRegistrationType.HorizonScanning,
        }.Template.ShouldBe(EmailTemplateType.PreRegistrationOrganisationTypeChanged);
    }

    [Theory]
    [InlineData(OrganisationRegistrationType.TreatmentMedicines, "treatment medicines")]
    [InlineData(OrganisationRegistrationType.PreventativeVaccines, "preventative vaccines")]
    [InlineData(
        OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines,
        "treatment medicines and preventative vaccines"
    )]
    [InlineData(OrganisationRegistrationType.HorizonScanning, "horizon scanning")]
    [InlineData(OrganisationRegistrationType.StrategicReporting, "strategic reporting")]
    public void GetHtmlContent_NamesTheNewOrganisationType(
        OrganisationRegistrationType type,
        string label
    )
    {
        Html(type)
            .ShouldContain(
                $"<p>Thank you for your request to register for UK PharmaScan. The organisation type that you requested has been changed by the approval body to {label}.</p>"
            );
    }

    // Emails are queued as JSON, so the new type has to survive the trip.
    [Fact]
    public void SendEmailCommand_WhenSerialised_KeepsTheOrganisationType()
    {
        var command = new SendEmailCommand
        {
            PersonIdentifier = PersonIdentifier.FromOrganisationRegistrationId(1),
            RecipientAddress = "jo.bloggs@acme.example",
            Email = new OrganisationTypeChangedEmail
            {
                OrganisationType = OrganisationRegistrationType.StrategicReporting,
            },
        };

        SendEmailCommand? read = JsonSerializer.Deserialize<SendEmailCommand>(
            JsonSerializer.Serialize(command)
        );

        read.ShouldNotBeNull()
            .Email.ShouldBeOfType<OrganisationTypeChangedEmail>()
            .OrganisationType.ShouldBe(OrganisationRegistrationType.StrategicReporting);
    }

    [Fact]
    public void GetHtmlContent_ContainsHelpDeskEmailLink()
    {
        Html(OrganisationRegistrationType.HorizonScanning)
            .ShouldContain(
                $"""<p>If you have any questions about this decision please contact UK PharmaScan helpdesk at <a href="mailto:{HelpDeskEmail}">{HelpDeskEmail}</a>.</p>"""
            );
    }

    [Fact]
    public void GetHtmlContent_ContainsGreetingAndSignOff()
    {
        string html = Html(OrganisationRegistrationType.HorizonScanning);

        html.ShouldStartWith("<p>Hello,</p>");
        html.ShouldEndWith("<p>UKPS team</p>");
    }
}
