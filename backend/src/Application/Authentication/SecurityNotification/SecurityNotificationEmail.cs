using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Authentication.SecurityNotification;

internal sealed record SecurityNotificationEmail : IEmail
{
    public string Subject => $"Your {FormattedChangedValue} was changed";
    public required ChangedUserData ChangedValue { get; init; }

    public EmailTemplateType Template =>
        ChangedValue switch
        {
            ChangedUserData.Password => EmailTemplateType.PasswordChanged,
            ChangedUserData.Email => EmailTemplateType.EmailChanged,
            ChangedUserData.AuthenticatorApp => EmailTemplateType.MfaUpdated,
            ChangedUserData.PhoneNumber => EmailTemplateType.PhoneNumberChanged,
            _ => throw new InvalidOperationException(
                $"No email template is defined for {nameof(ChangedUserData)}.{ChangedValue}."
            ),
        };

    private string FormattedChangedValue =>
        ChangedValue switch
        {
            ChangedUserData.Password => "password",
            ChangedUserData.Email => "email",
            ChangedUserData.AuthenticatorApp => "authenticator app",
            ChangedUserData.PhoneNumber => "phone number",
            _ => throw new InvalidOperationException(
                $"No display text is defined for {nameof(ChangedUserData)}.{ChangedValue}."
            ),
        };

    public string GetHtmlContent(EmailContextData contextData)
    {
        return $"""
            <p>Your {FormattedChangedValue} was recently changed.</p>
            <p>If you made this change, no further action is needed.</p>
            <p>If you didn't, please contact support at {contextData.HelpDeskEmailLink}.</p>
            """;
    }
}
