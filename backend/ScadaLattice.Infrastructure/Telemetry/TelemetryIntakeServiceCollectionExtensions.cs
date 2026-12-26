using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.Tags.Telemetry;

namespace ScadaLattice.Infrastructure.Telemetry;

public static class TelemetryIntakeServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="TelemetryIntake"/>. It needs an <c>ITagLookup</c>, today from <c>AddInMemoryTagRegistry</c>.
    /// Scoped, so it also fits a future scoped (database) registry; a singleton caller opens a scope for each step.
    /// </summary>
    public static IServiceCollection AddTelemetryIntake(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<TelemetryIntake>();
        return services;
    }
}
