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
    /// (<see cref="StaleTagMonitor"/>). In-memory branch only, next to <c>AddInMemoryTagRegistry</c>: the values are
    /// lost on restart. Calling it twice has no effect.
    /// </summary>
    public static IServiceCollection AddInMemoryCurrentTagValues(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ICurrentTagValueStore, InMemoryCurrentTagValueStore>();

        // Stand-in until SC-07 registers its adapter for the port. TryAdd never replaces a real adapter.
        services.TryAddSingleton<ITagReadingHistory, DevelopmentTagReadingHistory>();

        // Scoped, so it also fits a scoped adapter; a singleton caller opens a scope for each step.
        services.TryAddScoped<TagReadingRecorder>();
        services.AddHostedService<StaleTagMonitor>();
        return services;
    }
}
