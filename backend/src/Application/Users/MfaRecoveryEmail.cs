using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Users;

internal sealed record MfaRecoveryEmail : IEmail
{
    public string Subject => "Reset your UK PharmaScan authenticator";
    public EmailTemplateType Template => EmailTemplateType.MfaRecovery;
    public required Uri SignInLink { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>You have requested to reset your authenticator for UK PharmaScan. Please follow the link below to set up your authenticator.</p>
            <p><a href="{SignInLink.AbsoluteUri}">Set up authenticator</a></p>
            <p>If you have not requested this, please contact the UK PharmaScan helpdesk by emailing {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
