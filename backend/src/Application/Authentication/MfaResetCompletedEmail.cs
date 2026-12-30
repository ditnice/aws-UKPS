using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Authentication;

internal sealed record MfaResetCompletedEmail : IEmail
{
    public string Subject => "Your UK PharmaScan multi-factor authentication was reset";
    public EmailTemplateType Template => EmailTemplateType.MfaUpdated;

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>Your multi-factor authentication for UK PharmaScan was recently reset. You will be asked to set it up again the next time you sign in.</p>
            <p>If you did not do this, please contact the UK PharmaScan helpdesk immediately by emailing {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
