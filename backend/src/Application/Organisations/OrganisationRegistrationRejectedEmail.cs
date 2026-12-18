using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells the champion that their organisation's registration request has been rejected.
/// </summary>
internal sealed record OrganisationRegistrationRejectedEmail : IEmail
{
    public string Subject => "UKPS Organisation Registration Request Rejected";
    public EmailTemplateType Template => EmailTemplateType.OrganisationApplicationRejected;

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>Thank you for your request to register for UK PharmaScan. This email is to confirm that unfortunately your registration cannot be accepted at this time.</p>
            <p>If you have any questions about this decision please contact your relevant approval body:</p>
            <ul>
            <li>Association of the British Pharmaceutical Industry (ABPI) for pharmaceutical companies</li>
            <li>National Institute for Health and Care Excellence (NICE) for national horizon scanners and NHS users</li>
            <li>Joint Committee on Vaccination and Immunisation (JCVI) for preventative vaccine organisations</li>
            </ul>
            <p>If you have any questions about this decision please contact UK PharmaScan helpdesk at {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
