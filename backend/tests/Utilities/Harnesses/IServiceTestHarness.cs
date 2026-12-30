using Microsoft.Extensions.DependencyInjection;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Persistence;
using UKPS.Api.Tests.Utilities.MockInternalServices;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal interface IServiceTestHarness
{
    MockEmailService Emails { get; }
    MockAmazonCognitoIdentityProvider Cognito { get; }
    MockLoggerProvider Logs { get; }
    PasswordSignInTracker PasswordSignIns { get; }
    DateTime CurrentTime { get; }
    AppDbContext GetClearedContext();

    /// <summary>
    /// Handles the messages waiting in the outbox, as the background drain would, so that emails sent
    /// through it reach <see cref="Emails"/>.
    /// </summary>
    Task DrainOutbox();
}

internal interface IServiceTestHarness<TService> : IServiceTestHarness
    where TService : notnull
{
    TService Service { get; }

    IServiceTestHarness<TService> UpdateCurrentUser(Func<CurrentUser, CurrentUser> update);
    IServiceTestHarness<TService> UpdateCurrentTime(DateTime dateTime);
    IServiceTestHarness<TService> UpdateSessionId(CognitoSessionId? sessionId);
    IServiceTestHarness<TService> UpdateSessionAuthenticatedAt(DateTime? authenticatedAt);
    IServiceTestHarness<TService> ConfigureServices(
        Func<IServiceCollection, IServiceCollection> func
    );
}
