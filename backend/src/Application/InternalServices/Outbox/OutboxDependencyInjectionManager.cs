namespace UKPS.Api.Application.InternalServices.Outbox;

internal static class OutboxDependencyInjectionManager
{
    public static IServiceCollection AddOutboxServices(this IServiceCollection services)
    {
        services.AddSingleton<OutboxDrainSignal>();
        services.AddScoped<IOutbox, OutboxWriter>();
        return services;
    }
}
