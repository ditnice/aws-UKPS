using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Users;

internal sealed record EmailChangeVerificationRequestEmail : IEmail
{
    public string Subject => "New Email Verification Required";
    public EmailTemplateType Template => EmailTemplateType.ConfirmEmailChange;
    public required Uri EmailVerificationLink { get; init; }
    public required TimeSpan ExpiryTimespan { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Hello,</p>
            <p>You have requested to change the email address associated with your UK PharmaScan account. Please follow the link below to confirm your new email address.</p>
            <p>You might be required to sign in to the service using your original email address.</p>
            <p><a href="{EmailVerificationLink}">Update email</a></p>
            <p>This link will expire in {FormatExpiry(ExpiryTimespan)}.</p>
            <p>If you have not requested this change then please contact the UK PharmaScan helpdesk by emailing {contextData.HelpDeskEmailLink}.</p>
            <p>Kind regards,</p>
            <p>UKPS team</p>
            """;
    }

    private static string FormatExpiry(TimeSpan expiry)
    {
        var totalMinutes = (int)Math.Round(expiry.TotalMinutes);
        if (totalMinutes >= 60 && totalMinutes % 60 == 0)
        {
            var hours = totalMinutes / 60;
            return hours == 1 ? "1 hour" : $"{hours} hours";
        }

        return totalMinutes == 1 ? "1 minute" : $"{totalMinutes} minutes";
    }
}
