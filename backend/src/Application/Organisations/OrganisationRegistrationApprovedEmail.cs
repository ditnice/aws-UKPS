using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells the champion that their organisation's registration request has been approved.
/// </summary>
internal sealed record OrganisationRegistrationApprovedEmail : IEmail
{
    public string Subject => "UKPS Organisation Registration Request Approved";
    public EmailTemplateType Template => EmailTemplateType.OrganisationApplicationApproved;

    public string GetHtmlContent(EmailContextData contextData)
    {
        return """
            <p>Hello,</p>
            <p>Thank you for your request to register for UK PharmaScan. Your request has been approved and the user agreement has been shared with your organisation's signing authority.</p>
            <p>You will be notified once your signing authority has signed the user agreement and provided with details on how to set up your account.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
