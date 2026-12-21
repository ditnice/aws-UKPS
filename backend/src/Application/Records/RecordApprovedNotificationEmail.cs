using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

internal class RecordApprovedNotificationEmail : IEmail
{
    public string Subject => "UKPS Record Approved";
    public EmailTemplateType Template => EmailTemplateType.RecordApproved;
    public required int RecordId { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var content = $"""
            <p>
            Hello,<br>
            This email confirms that record {RecordId} has been approved by the Quality Assurance team and is now visible in UK PharmaScan to authorised horizon scanning organisations.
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
