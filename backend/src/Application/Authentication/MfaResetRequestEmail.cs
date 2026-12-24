using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Authentication;

internal sealed record MfaResetRequestEmail : IEmail
{
    public string Subject => "Reset your UK PharmaScan multi-factor authentication";
    public EmailTemplateType Template => EmailTemplateType.MfaRecovery;
    public required Uri MfaResetLink { get; init; }
    public required TimeSpan ExpiryTimespan { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>You have requested to reset your multi-factor authentication for UK PharmaScan. Please follow the link below and enter your email address and password to continue.</p>
            <p><a href="{MfaResetLink.AbsoluteUri}">Reset multi-factor authentication</a></p>
            <p>This link will expire in {ExpiryFormatter.Format(ExpiryTimespan)}.</p>
            <p>If you have not requested this, please contact the UK PharmaScan helpdesk by emailing {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
