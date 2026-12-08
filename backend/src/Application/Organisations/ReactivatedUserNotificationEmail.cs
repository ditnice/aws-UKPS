using System.Net;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

internal class ReactivatedUserNotificationEmail : IEmail
{
    public string Subject => "UKPS Membership Reactivated";
    public EmailTemplateType Template => EmailTemplateType.AccountReactivated;
    public required string OrganisationName { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var htmlEncodedOrgName = WebUtility.HtmlEncode(OrganisationName);
        var content = $"""
<p>
  Hello,<br>
  This email confirms that your UK PharmaScan account for {htmlEncodedOrgName} has been reactivated.
</p>

<p>
  If you have questions contact your organisation's champion user.
</p>

<p>
  Kind regards,<br>
  UKPS team
</p>
""";
        return content;
    }
}
