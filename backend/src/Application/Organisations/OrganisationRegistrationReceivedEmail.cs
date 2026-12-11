using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells the champion that their organisation's registration request has been received.
/// </summary>
internal sealed record OrganisationRegistrationReceivedEmail : IEmail
{
    public string Subject => "UKPS Organisation Registration Request Received";
    public EmailTemplateType Template => EmailTemplateType.OrganisationApplicationSubmitted;

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>Thank you for your request to register for UK PharmaScan. Your request will now be assessed by the relevant approval body. You will be notified of the result of your request.</p>
            <p>If you have any questions about the organisation registration process, contact the UK PharmaScan helpdesk at {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
