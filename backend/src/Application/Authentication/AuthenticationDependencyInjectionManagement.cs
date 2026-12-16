using Amazon;
using Amazon.CognitoIdentityProvider;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.Application.Authentication;

internal static class AuthenticationDependencyInjectionManagement
{
    public static IServiceCollection AddAuthenticationServices(this IServiceCollection services)
    {
        services.TryAddScoped<IIdentityService, CognitoIdentityService>();
        services.TryAddScoped<IReauthenticationService, ReauthenticationService>();
        services.TryAddScoped<IAmazonCognitoIdentityProvider>(
            sp => new AmazonCognitoIdentityProviderClient(CreateCognitoConfig(sp))
        );
        services.TryAddKeyedScoped<IAmazonCognitoIdentityProvider>(
            CognitoIdentityService.NoRetryClientKey,
            (sp, _) =>
            {
                AmazonCognitoIdentityProviderConfig config = CreateCognitoConfig(sp);
                config.MaxErrorRetry = 0;
                // Stale connection retries are not limited by MaxErrorRetry.
                config.MaxStaleConnectionRetries = 0;
                return new AmazonCognitoIdentityProviderClient(config);
            }
        );
        return services;
    }

    private static AmazonCognitoIdentityProviderConfig CreateCognitoConfig(IServiceProvider sp)
    {
        CognitoOptions options = sp.GetRequiredService<IOptions<CognitoOptions>>().Value;
        return new AmazonCognitoIdentityProviderConfig
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region),
            ServiceURL = options.ServiceUrl.AbsoluteUri,
        };
    }
}
