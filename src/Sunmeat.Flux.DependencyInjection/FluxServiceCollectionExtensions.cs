using Microsoft.Extensions.DependencyInjection;

namespace Sunmeat.Flux.DependencyInjection;

/// <summary>
/// Adds Microsoft.Extensions.DependencyInjection integration for Flux.
/// </summary>
public static class FluxServiceCollectionExtensions
{
    /// <summary>
    /// Registers Flux and its handlers in the service collection.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configure">Optional handler, behavior, and assembly-scan registrations.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddFlux(
        this IServiceCollection services,
        Action<FluxOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(descriptor => descriptor.ServiceType == typeof(IFlux)))
        {
            throw new InvalidOperationException("Flux has already been registered in this service collection.");
        }

        var options = new FluxOptions();
        var scopeOwner = new object();
        configure?.Invoke(options);
        options.RegisterServices(services);

        services.AddSingleton<IFlux>(serviceProvider =>
        {
            var builder = Flux.Create(options.EventPublicationOptions);
            var scopeFactory = serviceProvider.GetRequiredService<IServiceScopeFactory>();
            options.Apply(builder, scopeFactory, scopeOwner);
            return builder.Build();
        });
        services.AddSingleton<ISender>(serviceProvider => serviceProvider.GetRequiredService<IFlux>());
        services.AddSingleton<IPublisher>(serviceProvider => serviceProvider.GetRequiredService<IFlux>());
        services.AddSingleton<IEventBus>(serviceProvider => serviceProvider.GetRequiredService<IFlux>());
        return services;
    }
}
