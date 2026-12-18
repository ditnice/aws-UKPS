using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.Organisations.Dtos;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells the champion that an approval body changed the organisation type they registered with,
/// before the registration was approved.
/// </summary>
internal sealed record OrganisationTypeChangedEmail : IEmail
{
    public string Subject => "UKPS Organisation Type Changed";
    public EmailTemplateType Template => EmailTemplateType.PreRegistrationOrganisationTypeChanged;

    /// <summary>The organisation type it was changed to.</summary>
    public required OrganisationRegistrationType OrganisationType { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>Thank you for your request to register for UK PharmaScan. The organisation type that you requested has been changed by the approval body to {Label(
                OrganisationType
            )}.</p>
            <p>If you have any questions about this decision please contact UK PharmaScan helpdesk at {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }

    private static string Label(OrganisationRegistrationType type) =>
        type switch
        {
            OrganisationRegistrationType.TreatmentMedicines => "treatment medicines",
            OrganisationRegistrationType.PreventativeVaccines => "preventative vaccines",
            OrganisationRegistrationType.TreatmentMedicinesAndPreventativeVaccines =>
                "treatment medicines and preventative vaccines",
            OrganisationRegistrationType.HorizonScanning => "horizon scanning",
            OrganisationRegistrationType.StrategicReporting => "strategic reporting",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
        };
}
