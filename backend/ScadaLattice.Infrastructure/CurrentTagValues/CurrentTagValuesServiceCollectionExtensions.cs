using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

public static class CurrentTagValuesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory current values, <see cref="TagReadingRecorder"/> and the background stale check
    /// (<see cref="StaleTagMonitor"/>). In-memory branch only, next to <c>AddInMemoryTagRegistry</c>, which is needed
    /// because the value of a removed tag is removed too. The values are lost on restart. Values that become STALE are recorded in the SC-09 audit, so an audit store must be registered.
    /// Calling it twice has no effect.
    /// </summary>
    public static IServiceCollection AddInMemoryCurrentTagValues(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<InMemoryCurrentTagValueStore>();
        services.TryAddSingleton<RegisteredTagValueStore>();
        services.TryAddSingleton<ICurrentTagValueStore>(provider =>
            ActivatorUtilities.CreateInstance<AuditedCurrentTagValueStore>(
                provider, provider.GetRequiredService<RegisteredTagValueStore>()));

        // Stand-in until SC-07 registers its adapter for the port. TryAdd never replaces a real adapter.
        services.TryAddSingleton<ITagReadingHistory, DevelopmentTagReadingHistory>();

        // Scoped, so it also fits a scoped adapter; a singleton caller opens a scope for each step.
        services.TryAddSingleton<StepSequenceTracker>();
        services.TryAddScoped<TagReadingRecorder>();
        return services.AddStaleTagMonitor();
    }

    /// <summary>
    /// Registers the stale check. The number 30 in a configuration file is read as 30 days, which would turn the check
    /// off without any error, so a limit of a day or more stops the application at startup.
    /// </summary>
    internal static IServiceCollection AddStaleTagMonitor(this IServiceCollection services)
    {
        services.AddOptions<StaleTagOptions>().Validate(
            options => options.FreshnessLimit < TimeSpan.FromDays(1),
            "The freshness limit must be shorter than one day. Write it as hh:mm:ss, for example 00:00:30.");
        return services.AddHostedService<StaleTagMonitor>();
    }
}
