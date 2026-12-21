using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

/// <summary>
/// Tells an approval body's members that an organisation's registration request is theirs to
/// review.
/// </summary>
internal sealed record OrganisationAwaitingApprovalEmail : IEmail
{
    public string Subject => "UKPS Organisation Awaiting Approval";
    public EmailTemplateType Template => EmailTemplateType.OrganisationAwaitingApproval;

    public string GetHtmlContent(EmailContextData contextData)
    {
        return """
            <p>Hello,</p>
            <p>An organisation has requested access to UK PharmaScan. You can sign in to the service to review and respond to this request.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
