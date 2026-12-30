using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Authorisation;
using UKPS.Api.Application.InternalServices.Communication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Application.InternalServices.UserOnboarding;
using UKPS.Api.Application.Organisations;
using UKPS.Api.Application.RecordForms;
using UKPS.Api.Application.Records;
using UKPS.Api.Application.Users;

namespace UKPS.Api.Application;

internal static class DependencyInjectionManager
{
    public static IServiceCollection AddUkpsServices(this IServiceCollection services)
    {
        services.TryAddScoped<IIdentityService, CognitoIdentityService>();

        // TODO URP 394: Add implementation for ISetupLinkCreator
        services.TryAddScoped(static _ => Substitute.For<ISetupLinkCreator>());

        // TODO URP 405: Implement the IEmailService
        services.TryAddScoped(static _ => Substitute.For<IEmailService>());

        services.TryAddScoped<UserOnboardingService>();
        services.TryAddScoped<CurrentDbUserEntityService>();
        services.TryAddScoped<MfaAuditWriter>();
        services.TryAddScoped<PasswordSignInTracker>();
        services.TryAddScoped<IdentityAuthenticationResultMapper>();
        services.TryAddScoped<ILoginService, LoginService>();
        services.TryAddScoped<IMfaRecoveryService, MfaRecoveryService>();
        services.TryAddScoped<IDateTimeProvider, SystemDateTimeProvider>();
        services.TryAddScoped<IOrganisationAuthoriser, OrganisationAuthoriser>();
        services.TryAddScoped<IOrganisationService, OrganisationService>();
        services.TryAddScoped<IOrganisationRegistrationService, OrganisationRegistrationService>();
        services.TryAddScoped<IRecordService, RecordService>();
        services.TryAddScoped<IQaWorklistService, QaWorklistService>();
        services.TryAddScoped<IAllRecordsService, AllRecordsService>();
        services.TryAddScoped<
            IOrganisationRegistrationReviewService,
            OrganisationRegistrationReviewService
        >();
        services.TryAddScoped<
            IOrganisationRegistrationActionService,
            OrganisationRegistrationActionService
        >();
        services.TryAddScoped<RecordNotificationSender>();
        services.TryAddScoped<IQaReviewService, QaReviewService>();
        services.TryAddScoped<IUserRegistrationService, UserRegistrationService>();
        services.TryAddScoped<IOrganisationMembershipService, OrganisationMembershipService>();
        services.TryAddScoped<AuthorisedUserActionsFinder>();
        services.TryAddScoped<IUserService, UserService>();
        services.TryAddScoped<IRecordViewService, RecordViewService>();
        services.TryAddScoped<IRecordStatusService, RecordStatusService>();
        services.TryAddScoped<IRecordCreationService, RecordCreationService>();
        services.AddAuthenticationServices();
        services.AddEmailServices();
        services.AddOutboxServices();
        services.AddRecordFormServices();
        services.TryAddScoped<IUserAdministrationService, UserAdministrationService>();
        services.TryAddScoped<IIdentityAdministrationService, IdentityAdministrationService>();

        return services;
    }
}
