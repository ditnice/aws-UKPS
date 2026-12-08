using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Persistence.Enums;
using UKPS.Api.WebApi.CustomResponses;
using UKPS.Api.WebApi.InternalServices.Authentication;
using UKPS.Api.WebApi.InternalServices.Identity;

namespace UKPS.Api.WebApi;

internal static class AwsAuthenticationExtensions
{
    public static void AddAwsBearerAuthentication(this WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        DevAuthenticationOptions devAuthenticationConfiguration =
            builder
                .Configuration.GetSection(DevAuthenticationOptions.SectionName)
                .Get<DevAuthenticationOptions>()
            ?? new DevAuthenticationOptions();

        if (devAuthenticationConfiguration.IsEnabled)
        {
            ConfigureDevAuthentication(builder.Services, devAuthenticationConfiguration.UserRole);
            return;
        }

        ConfigureStandardAuthentication(builder);
    }

    private static void ConfigureStandardAuthentication(WebApplicationBuilder builder)
    {
        builder.Services.TryAddTransient<ITokenValidationHandler, TokenValidationHandler>();
        builder
            .Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                Uri authority = RetrieveAuthority(builder);

                options.Authority = authority.AbsoluteUri;

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateLifetime = true,
                    // The default skew is 5 minutes, so the API accepted access tokens for up to
                    // 20 minutes while the frontend proxy, which allows none, rejected them after
                    // 15. A save then succeeded without refreshing, and the next page load sent
                    // the user to renew or sign in. A small allowance keeps the two close.
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidateIssuer = true,
                    ValidIssuer = authority.AbsoluteUri,
                    ValidateIssuerSigningKey = true,

                    // Amazon Cognito access tokens do not contain an `aud` claim. Instead, the
                    // Cognito app client is identified by the `client_id` claim. Consequently,
                    // ValidateAudience cannot be used to validate Cognito access tokens in the
                    // same way it can be used for ID tokens. The client ID is validated separately
                    // when the token is validated.
#pragma warning disable CA5404 // Do not disable token validation checks
                    ValidateAudience = false,
#pragma warning restore CA5404 // Do not disable token validation checks
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = HandleOnMessageReceived,
                    OnTokenValidated = ctx => HandleOnTokenValidated(ctx),
                    OnChallenge = HandleOnChallenge,
                };
            });
    }

    private static void ConfigureDevAuthentication(IServiceCollection services, UserRole userRole)
    {
        var authOptions = new DevAuthenticationClaims().UpdateClaim(
            new Claim(UkpsClaimTypes.UserRole, userRole.ToString())
        );
        services.AddSingleton(authOptions);

        services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = DevAuthHandler.AuthenticationScheme;
                options.DefaultChallengeScheme = DevAuthHandler.AuthenticationScheme;
            })
            .AddScheme<AuthenticationSchemeOptions, DevAuthHandler>(
                DevAuthHandler.AuthenticationScheme,
                _ => { }
            );
    }

    private static Uri RetrieveAuthority(WebApplicationBuilder builder)
    {
        try
        {
            var configuration =
                builder.Configuration.GetSection(CognitoOptions.SectionName).Get<CognitoOptions>()
                ?? throw new InvalidOperationException(
                    $"Jwt configuration section [{CognitoOptions.SectionName}] is missing or invalid."
                );
            return new Uri(configuration.ServiceUrl, configuration.UserPoolId);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Jwt configuration section [{CognitoOptions.SectionName}] is missing or invalid.",
                ex
            );
        }
    }

    private static Task HandleOnMessageReceived(MessageReceivedContext context)
    {
        context.Token = context.Request.Cookies["access_token"];
        return Task.CompletedTask;
    }

    private static Task HandleOnTokenValidated(TokenValidatedContext context)
    {
        var handler =
            context.HttpContext.RequestServices.GetRequiredService<ITokenValidationHandler>();
        return handler.Handle(context, context.HttpContext.RequestAborted);
    }

    private static async Task HandleOnChallenge(JwtBearerChallengeContext ctx)
    {
        ctx.HandleResponse();

        var problemDetails = new AuthenticationProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Code = Enum.TryParse<AuthenticationFailCode>(
                ctx.AuthenticateFailure?.Message,
                out var code
            )
                ? code
                : null,
        };

        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsJsonAsync(problemDetails);
    }
}
