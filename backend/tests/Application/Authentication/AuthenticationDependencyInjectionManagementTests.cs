using System.Net;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Shouldly;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;

namespace UKPS.Api.Tests.Application.Authentication;

public sealed class AuthenticationDependencyInjectionManagementTests
{
    [Fact]
    public void AddAuthenticationServices_ShouldRegisterIdentityService()
    {
        using var provider = CreateServiceProvider();

        var service = provider.GetService<IIdentityService>();

        service.ShouldNotBeNull();
        service.ShouldBeOfType<CognitoIdentityService>();
    }

    [Fact]
    public void AddAuthenticationServices_ShouldRegisterAmazonCognitoIdentityProvider()
    {
        using var provider = CreateServiceProvider();

        var client = provider.GetService<IAmazonCognitoIdentityProvider>();

        client.ShouldNotBeNull();
        client.ShouldBeOfType<AmazonCognitoIdentityProviderClient>();
    }

    [Fact]
    public void AddAuthenticationServices_ShouldRegisterServicesAsScoped()
    {
        var services = CreateServices();

        var authenticationRegistration = services.Single(x =>
            x.ServiceType == typeof(IIdentityService)
        );

        authenticationRegistration.Lifetime.ShouldBe(ServiceLifetime.Scoped);

        var cognitoRegistration = services.Single(x =>
            x.ServiceType == typeof(IAmazonCognitoIdentityProvider) && !x.IsKeyedService
        );

        cognitoRegistration.Lifetime.ShouldBe(ServiceLifetime.Scoped);
    }

    [Fact]
    public void AddAuthenticationServices_ShouldNotOverrideExistingRegistrations()
    {
        var services = CreateServices();

        var cognito = Substitute.For<IAmazonCognitoIdentityProvider>();

        services.AddScoped(_ => cognito);

        services.AddAuthenticationServices();

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IAmazonCognitoIdentityProvider>().ShouldBe(cognito);
    }

    [Fact]
    public void AddAuthenticationServices_ShouldDeriveServiceUrlFromRegionIfServiceRulIsNotSet()
    {
        var services = CreateServices(x => x with { ServiceUrlOverride = null });
        using var provider = services.BuildServiceProvider();

        CognitoOptions options = provider.GetRequiredService<IOptions<CognitoOptions>>().Value;
        var client = provider.GetRequiredService<IAmazonCognitoIdentityProvider>();
        client.Config.ServiceURL.ShouldBe($"https://cognito-idp.{options.Region}.amazonaws.com/");
    }

    [Fact]
    public void AddAuthenticationServices_ShouldOnlyDisableRetriesOnTheNoRetryClient()
    {
        using var provider = CreateServiceProvider();

        var client = provider.GetRequiredService<IAmazonCognitoIdentityProvider>();
        var noRetryClient = provider.GetRequiredKeyedService<IAmazonCognitoIdentityProvider>(
            CognitoIdentityService.NoRetryClientKey
        );

        noRetryClient.Config.MaxErrorRetry.ShouldBe(0);
        noRetryClient.Config.MaxStaleConnectionRetries.ShouldBe(0);
        noRetryClient.Config.ServiceURL.ShouldBe(client.Config.ServiceURL);
        client.Config.MaxErrorRetry.ShouldBeGreaterThan(0);
        client.Config.MaxStaleConnectionRetries.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task NoRetryClient_WhenCognitoFails_ShouldSendOneRequest()
    {
        int requests = 0;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.Run(context =>
        {
            Interlocked.Increment(ref requests);
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            return Task.CompletedTask;
        });
        await server.StartAsync(TestContext.Current.CancellationToken);
        var services = CreateServices(x =>
            x with
            {
                ServiceUrlOverride = new Uri(server.Urls.Single()),
            }
        );
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredKeyedService<IAmazonCognitoIdentityProvider>(
            CognitoIdentityService.NoRetryClientKey
        );

        await Should.ThrowAsync<AmazonCognitoIdentityProviderException>(() =>
            client.ChangePasswordAsync(
                new ChangePasswordRequest
                {
                    AccessToken = "access-token",
                    PreviousPassword = "current-password",
                    ProposedPassword = "new-password",
                },
                TestContext.Current.CancellationToken
            )
        );

        requests.ShouldBe(1);
    }

    private static ServiceCollection CreateServices(
        Func<CognitoOptions, CognitoOptions>? modifier = null
    )
    {
        var services = new ServiceCollection();

        var configuration = modifier is null
            ? CreateCognitoConfiguration()
            : modifier(CreateCognitoConfiguration());
        services.AddSingleton(Options.Create(configuration));

        services.AddAuthenticationServices().AddLogging(x => x.AddConsole());

        return services;
    }

    private static ServiceProvider CreateServiceProvider()
    {
        var services = CreateServices();

        return services.BuildServiceProvider();
    }

    private static CognitoOptions CreateCognitoConfiguration() =>
        new()
        {
            ClientId = "client-id",
            Region = "region",
            ServiceUrlOverride = new Uri("https://cognito.example.com"),
            ClientSecret = "client-secret",
            UserPoolId = "user-pool-id",
        };
}
