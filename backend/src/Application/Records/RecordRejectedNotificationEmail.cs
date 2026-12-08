using System.Net;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

internal class RecordRejectedNotificationEmail : IEmail
{
    public string Subject => "UKPS Record Rejected";
    public EmailTemplateType Template => EmailTemplateType.RecordRejected;
    public required int RecordId { get; init; }
    public required string RequestedChanges { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var content = $"""
            <p>
            Hello,<br>
            This email confirms that record {RecordId} has been rejected by the Quality Assurance team for the following reason:<br>
            {WebUtility.HtmlEncode(RequestedChanges).ReplaceLineEndings("<br>")}
            </p>

            <p>
            Make the requested changes and resubmit the record.
            </p>

            <p>
            If you have questions, contact the UK PharmaScan helpdesk at {contextData.HelpDeskEmailLink}.
            </p>

            <p>
            Kind regards,<br>
            UKPS team
            </p>
            """;
        return content;
    }
}
