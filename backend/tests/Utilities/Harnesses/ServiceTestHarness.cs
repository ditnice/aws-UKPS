using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using UKPS.Api.Application;
using UKPS.Api.Application.Authentication;
using UKPS.Api.Application.InternalServices.Hosting;
using UKPS.Api.Application.InternalServices.Identity;
using UKPS.Api.Application.InternalServices.Outbox;
using UKPS.Api.Application.InternalServices.Temporal;
using UKPS.Api.Persistence;
using UKPS.Api.Tests.Utilities.MockInternalServices;

namespace UKPS.Api.Tests.Utilities.Harnesses;

internal sealed class ServiceTestHarness<TService> : IServiceTestHarness<TService>
    where TService : notnull
{
    public TService Service =>
        _serviceCollection.BuildServiceProvider().GetRequiredService<TService>();

    public PasswordSignInTracker PasswordSignIns =>
        _serviceCollection.BuildServiceProvider().GetRequiredService<PasswordSignInTracker>();

    public DateTime CurrentTime => _timeProvider.GetUtcNow();

    public MockEmailService Emails { get; } = new();
    public MockAmazonCognitoIdentityProvider Cognito { get; } = new();
    public MockLoggerProvider Logs { get; } = new();

    private readonly ICurrentUserInfoService _mockCurrentUserInfoService;
    private CurrentUser _currentUser = AuthorisationTestConstants.DefaultCurrentUser;
    private CognitoSessionId? _sessionId = AuthorisationTestConstants
        .DefaultCurrentUser
        .CurrentSessionId;
    private DateTime? _sessionAuthenticatedAt;
    private IDateTimeProvider _timeProvider = new SystemDateTimeProvider();
    private IServiceCollection _serviceCollection;
    private readonly AppDbContext _appContext;

    public ServiceTestHarness(AppDbContext context)
    {
        _appContext = context;
        _mockCurrentUserInfoService = Substitute.For<ICurrentUserInfoService>();
        _mockCurrentUserInfoService.GetCurrentUserInfo().Returns(_ => _currentUser);
        _mockCurrentUserInfoService
            .GetCurrentCognitoUsername()
            .Returns(_ => _currentUser.CognitoUsername);
        _mockCurrentUserInfoService.GetCurrentSessionId().Returns(_ => _sessionId);
        _mockCurrentUserInfoService
            .GetCurrentSessionAuthenticatedAt()
            .Returns(_ => _sessionAuthenticatedAt);
        _serviceCollection = new ServiceCollection()
            .AddScoped(_ => GetClearedContext())
            .AddSingleton<IDbContextFactory<AppDbContext>>(
                new SharedOptionsDbContextFactory(GetContextOptions(context))
            )
            .AddUkpsServices()
            .AddTransient(_ => _mockCurrentUserInfoService)
            .AddTransient(_ => Cognito.Mock)
            .AddKeyedTransient(CognitoIdentityService.NoRetryClientKey, (_, _) => Cognito.Mock)
            .AddTransient(_ => Emails.Mock)
            .AddSingleton(_ => _timeProvider)
            .AddSingleton(_ => Substitute.For<IEmailVerificationLinkCreator>())
            .AddSingleton(_ => Substitute.For<ISignInLinkCreator>())
            .AddSingleton(_ => Substitute.For<IMfaResetLinkCreator>())
            .AddLogging(x =>
            {
                x.ClearProviders();
                x.AddProvider(Logs);
            });
    }

    public ServiceTestHarness(IServiceTestHarness harness)
        : this(harness.GetClearedContext())
    {
        Emails = harness.Emails;
        Cognito = harness.Cognito;
    }

    private static DbContextOptions<AppDbContext> GetContextOptions(AppDbContext context) =>
        context.GetService<IDbContextOptions>() is DbContextOptions<AppDbContext> options
            ? options
            : throw new InvalidOperationException("AppDbContext has no typed options.");

    public async Task DrainOutbox()
    {
        await using ServiceProvider provider = _serviceCollection.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        bool drained = await scope
            .ServiceProvider.GetRequiredService<OutboxDrainer>()
            .Drain(TestContext.Current.CancellationToken);
        if (!drained)
        {
            throw new InvalidOperationException("Another drain is running.");
        }
    }

    public AppDbContext GetClearedContext()
    {
        _appContext.ChangeTracker.Clear();
        return _appContext;
    }

    public IServiceTestHarness<TService> UpdateCurrentUser(Func<CurrentUser, CurrentUser> update)
    {
        _currentUser = update(_currentUser);
        return this;
    }

    public IServiceTestHarness<TService> UpdateCurrentTime(DateTime dateTime)
    {
        _timeProvider = new FakeDateTimeProvider(dateTime);
        return this;
    }

    public IServiceTestHarness<TService> UpdateSessionId(CognitoSessionId? sessionId)
    {
        _sessionId = sessionId;
        return this;
    }

    public IServiceTestHarness<TService> UpdateSessionAuthenticatedAt(DateTime? authenticatedAt)
    {
        _sessionAuthenticatedAt = authenticatedAt;
        return this;
    }

    public IServiceTestHarness<TService> ConfigureServices(
        Func<IServiceCollection, IServiceCollection> func
    )
    {
        _serviceCollection = func(_serviceCollection);
        return this;
    }
}
