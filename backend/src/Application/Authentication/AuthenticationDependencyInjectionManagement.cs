using System.Diagnostics.CodeAnalysis;
using Amazon;
using Amazon.CognitoIdentityProvider;
using Amazon.Runtime;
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
                config.HttpClientFactory = new UnpooledHttpClientFactory();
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

    // Without retries, reusing a connection that Cognito has closed would fail the request.
    private sealed class UnpooledHttpClientFactory : HttpClientFactory
    {
        [SuppressMessage(
            "Reliability",
            "CA2000:Dispose objects before losing scope",
            Justification = "The HttpClient disposes its handler."
        )]
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) =>
            new(
                new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    PooledConnectionLifetime = TimeSpan.Zero,
                }
            );
    }
}
