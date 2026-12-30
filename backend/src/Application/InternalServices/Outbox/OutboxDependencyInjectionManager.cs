namespace UKPS.Api.Application.InternalServices.Outbox;

internal static class OutboxDependencyInjectionManager
{
    public static IServiceCollection AddOutboxServices(this IServiceCollection services)
    {
        services.AddSingleton<OutboxDrainSignal>();
        services.AddScoped<IOutbox, OutboxWriter>();
        services.AddScoped<IOutboxMessageHandler, SendEmailOutboxHandler>();
        services.AddScoped<OutboxDrainer>();
        services.AddScoped<OutboxMonitor>();
        services.AddHostedService<OutboxDrainService>();
        return services;
    }
}
