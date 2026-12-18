using System.Net;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

internal class DeactivatedUserNotificationEmail : IEmail
{
    public string Subject => "UKPS Membership Deactivated";
    public EmailTemplateType Template => EmailTemplateType.AccountDeactivated;
    public required string OrganisationName { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var htmlEncodedOrgName = WebUtility.HtmlEncode(OrganisationName);
        var content = $"""
<p>
  Hello,<br>
  This email confirms that your UK PharmaScan account for {htmlEncodedOrgName} has been deactivated.
</p>

<p>
  If you have questions or want to restore access to UK PharmaScan, contact your organisation's champion user.
</p>

<p>
  Kind regards,<br>
  UKPS team
</p>
""";
        return content;
    }
}
