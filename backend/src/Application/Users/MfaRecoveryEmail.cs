using UKPS.Api.Application.InternalServices.Communication;

namespace UKPS.Api.Application.Users;

// TODO(URP-713): wording is still being agreed: "You have requested..." and the
// 30-minute expiry (the sign-in link does not expire). Kept as the approved template for now.
internal sealed record MfaRecoveryEmail : IEmail
{
    public string Subject => "Reset your UK PharmaScan authenticator";
    public required Uri SignInLink { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>You have requested to reset your authenticator for UK PharmaScan. Please follow the link below to set up your authenticator.</p>
            <p><a href="{SignInLink}">Set up authenticator</a></p>
            <p>This link will expire in 30 minutes.</p>
            <p>If you have not requested this change then please contact the UK PharmaScan helpdesk by emailing {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }
}
