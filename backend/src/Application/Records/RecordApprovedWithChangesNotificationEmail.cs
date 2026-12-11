using System.Net;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

internal class RecordApprovedWithChangesNotificationEmail : IEmail
{
    public string Subject => "UKPS Record Approved With Requested Changes";
    public EmailTemplateType Template => EmailTemplateType.RecordApprovedWithChanges;
    public required int RecordId { get; init; }
    public required string RequestedChanges { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var content = $"""
            <p>
            Hello,<br>
            This email confirms that record {RecordId} has been approved by the Quality Assurance team and is now visible in UK PharmaScan to authorised horizon scanning organisations.
            </p>

            <p>
            The Quality Assurance team has requested the following updates to make sure horizon scanning organisations have the information they need:<br>
            {WebUtility.HtmlEncode(RequestedChanges).ReplaceLineEndings("<br>")}
            </p>

            <p>
            Please make the requested changes and resubmit the record.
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
