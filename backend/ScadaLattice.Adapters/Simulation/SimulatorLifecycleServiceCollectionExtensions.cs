using ScadaLattice.Infrastructure.SimulationRuntime;

namespace ScadaLattice.Adapters.Simulation;

/// <summary>
/// Registers simulator instance lifecycle in the application: the lifecycle services, the simulation worker that
/// runs with the host and, in Development only, the stand-in authorization and audit ports.
/// </summary>
public static class SimulatorLifecycleServiceCollectionExtensions
{
    /// <summary>Simulated time of one step, in seconds. One second when not set.</summary>
    public const string StepSecondsKey = "Simulation:StepSeconds";

    /// <summary>Wall-clock time between two steps, in milliseconds. One second when not set.</summary>
    public const string TickIntervalKey = "Simulation:TickIntervalMilliseconds";

    /// <summary>
    /// Registers the lifecycle and the simulation worker. Call it after the instance store is registered.
    /// Outside Development the real lifecycle authorization and audit adapters must be registered as well.
    /// </summary>
    /// <exception cref="InvalidOperationException">A simulation setting is not a positive number.</exception>
    public static IServiceCollection AddSimulatorLifecycle(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var stepSeconds = ReadPositive(configuration, StepSecondsKey, 1.0);
        var tickMilliseconds = ReadPositive(configuration, TickIntervalKey, 1000.0);

        services.AddSimulationLifecycle(stepSeconds, TimeSpan.FromMilliseconds(tickMilliseconds));

        if (environment.IsDevelopment())
        {
            // Allow-all authorization and in-memory audit must never run outside Development.
            services.AddDevelopmentLifecyclePorts();
        }

        services.AddHostedService<SimulationWorkerHostedService>();
        return services;
    }

    private static double ReadPositive(IConfiguration configuration, string key, double defaultValue)
    {
        double? configured;
        try
        {
            configured = configuration.GetValue<double?>(key);
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{key} must be a positive number.", exception);
        }

        var value = configured ?? defaultValue;
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new InvalidOperationException($"{key} must be a positive number.");
        }

        return value;
    }
}