using System.Net;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Organisations;

internal class UserRegisterEmail : IEmail
{
    public string Subject => "UKPS Requested Access";
    public EmailTemplateType Template => EmailTemplateType.AccessRequestSubmitted;
    public required string OrganisationName { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var htmlEncodedOrgName = WebUtility.HtmlEncode(OrganisationName);
        var content = $"""
<p>
  Hello,<br>
  This email confirms that your UK PharmaScan account for {htmlEncodedOrgName} has been requested.
</p>

<p>
  Kind regards,<br>
  UKPS team
</p>
""";
        return content;
    }
}
