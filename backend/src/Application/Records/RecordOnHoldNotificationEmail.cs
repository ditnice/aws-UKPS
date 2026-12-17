using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.Records;

internal class RecordOnHoldNotificationEmail : IEmail
{
    public string Subject => "UKPS Record On Hold";
    public EmailTemplateType Template => EmailTemplateType.RecordOnHold;
    public required int RecordId { get; init; }

    public string GetHtmlContent(EmailContextData contextData)
    {
        var content = $"""
            <p>
            Hello,<br>
            This email confirms that record {RecordId} has been placed on hold.
            </p>

            <p>
            This record cannot be updated until the hold has been removed. You will receive reminder emails every 6 months to review the hold.
            </p>

            <p>
            The record will remain visible to horizon scanning organisations.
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
