using System.Text.Json.Serialization;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.Authentication.SecurityNotification;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Users;
using UKPS.Api.Persistence.Enums;

namespace UKPS.Api.Application.InternalServices.Communication;

/// <summary>
/// Represents the content of an email message.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(UserSignUpRequestEmail), "UserSignUpRequest")]
[JsonDerivedType(typeof(ReactivatedUserNotificationEmail), "ReactivatedUserNotification")]
[JsonDerivedType(typeof(DeactivatedUserNotificationEmail), "DeactivatedUserNotification")]
[JsonDerivedType(typeof(UserAddedToOrganisationEmail), "UserAddedToOrganisation")]
[JsonDerivedType(typeof(RecordArchivedNotificationEmail), "RecordArchivedNotification")]
[JsonDerivedType(typeof(RecordOnHoldNotificationEmail), "RecordOnHoldNotification")]
[JsonDerivedType(typeof(MfaRecoveryEmail), "MfaRecoveryEmail")]
[JsonDerivedType(typeof(MfaResetRequestEmail), "MfaResetRequestEmail")]
[JsonDerivedType(typeof(MfaResetCompletedEmail), "MfaResetCompletedEmail")]
[JsonDerivedType(
    typeof(UserMembershipRequestApprovedExistingUserEmail),
    "UserMembershipRequestApprovedExistingUser"
)]
[JsonDerivedType(
    typeof(UserMembershipRequestApprovedNotificationEmail),
    "UserMembershipRequestApprovedNotification"
)]
[JsonDerivedType(typeof(UserRegisterEmail), "userRegisterEmail")]
[JsonDerivedType(
    typeof(UserMembershipRequestRejectedNotificationEmail),
    "UserMembershipRequestRejectedNotification"
)]
[JsonDerivedType(typeof(SecurityNotificationEmail), "SecurityNotificationEmail")]
[JsonDerivedType(
    typeof(EmailChangeVerificationRequestEmail),
    "EmailChangeVerificationRequestEmail"
)]
[JsonDerivedType(typeof(RecordApprovedNotificationEmail), "RecordApprovedNotification")]
[JsonDerivedType(
    typeof(RecordApprovedWithChangesNotificationEmail),
    "RecordApprovedWithChangesNotification"
)]
[JsonDerivedType(typeof(RecordRejectedNotificationEmail), "RecordRejectedNotification")]
[JsonDerivedType(
    typeof(OrganisationRegistrationReceivedEmail),
    "OrganisationRegistrationReceivedEmail"
)]
[JsonDerivedType(
    typeof(OrganisationRegistrationApprovedEmail),
    "OrganisationRegistrationApprovedEmail"
)]
[JsonDerivedType(
    typeof(OrganisationRegistrationRejectedEmail),
    "OrganisationRegistrationRejectedEmail"
)]
[JsonDerivedType(typeof(OrganisationAwaitingApprovalEmail), "OrganisationAwaitingApprovalEmail")]
[JsonDerivedType(typeof(OrganisationTypeChangedEmail), "OrganisationTypeChangedEmail")]
public interface IEmail
{
    /// <summary>
    /// Gets the subject of the email message.
    /// </summary>
    string Subject { get; }

    /// <summary>
    /// Gets the agreed template this email is sent as, recorded in the email audit.
    /// </summary>
    EmailTemplateType Template { get; }

    /// <summary>
    /// Gets the body content of the email message in HTML.
    /// </summary>
    string GetHtmlContent(EmailContextData contextData);
}
