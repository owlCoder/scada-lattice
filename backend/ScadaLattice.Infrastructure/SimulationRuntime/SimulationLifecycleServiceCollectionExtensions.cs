using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Infrastructure.SimulatorRegistry;

namespace ScadaLattice.Infrastructure.SimulationRuntime;

/// <summary>
/// Registers the simulator instance lifecycle: the lifecycle handler, the simulation runtime, the worker that
/// steps running instances and the default telemetry publisher. The instance store is registered separately and
/// before this call, for example with <c>AddInMemorySimulatorRegistry</c>.
/// </summary>
public static class SimulationLifecycleServiceCollectionExtensions
{
    /// <summary>
    /// Registers the lifecycle services. Each service is added only when it is not registered yet, so an adapter
    /// registered earlier is kept and calling this twice has no effect.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="stepSeconds">Simulated time of one step, in seconds.</param>
    /// <param name="tickInterval">Wall-clock time between two steps; one second when not given.</param>
    public static IServiceCollection AddSimulationLifecycle(
        this IServiceCollection services,
        double stepSeconds = 1.0,
        TimeSpan? tickInterval = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);

        // Lifecycle reads and changes the same instances that registration stores.
        services.TryAddSingleton<ISimulatorInstanceStateWriter>(ResolveStateWriter);
        services.TryAddSingleton<ILifecycleInstanceStore, LifecycleInstanceStore>();

        // One runtime object behind both names, so the handler and the worker share its per-instance gate.
        services.TryAddSingleton<SimulationRuntime>();
        services.TryAddSingleton<ISimulationRuntime>(provider => provider.GetRequiredService<SimulationRuntime>());

        // Scoped, because the handler depends on the caller's identity and the request correlation.
        services.TryAddScoped<ILifecycleHandler, LifecycleHandler>();

        services.TryAddSingleton<ITelemetryPublisher, InMemoryTelemetryPublisher>();
        services.TryAddSingleton(provider => new SimulationWorker(
            provider.GetRequiredService<SimulationRuntime>(),
            provider.GetRequiredService<ITelemetryPublisher>(),
            stepSeconds,
            tickInterval,
            provider.GetService<ILogger<SimulationWorker>>()));

        return services;
    }

    /// <summary>
    /// Registers the allow-all authorization and the in-memory audit of lifecycle operations, for local development
    /// and tests only. An adapter registered earlier is kept; an adapter added later with <c>AddSingleton</c>
    /// replaces them.
    /// </summary>
    public static IServiceCollection AddDevelopmentLifecyclePorts(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<ILifecycleAuthorizationPort, DevelopmentLifecycleAuthorizationPort>();
        services.TryAddSingleton<ILifecycleAuditPort, DevelopmentLifecycleAuditPort>();
        return services;
    }

    private static ISimulatorInstanceStateWriter ResolveStateWriter(IServiceProvider provider)
    {
        var repository = provider.GetRequiredService<ISimulatorInstanceRepository>();
        return repository as ISimulatorInstanceStateWriter
            ?? throw new InvalidOperationException(
                $"The instance store '{repository.GetType().Name}' does not support conditional state updates. "
                + "Register an ISimulatorInstanceStateWriter over the same store before AddSimulationLifecycle.");
    }
}