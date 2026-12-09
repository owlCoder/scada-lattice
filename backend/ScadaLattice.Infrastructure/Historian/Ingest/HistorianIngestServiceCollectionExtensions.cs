using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Historian.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.Historian.Ingest;
public static class HistorianIngestServiceCollectionExtensions
{
    /// <summary>
    /// Registers the telemetry queue (<see cref="ITelemetryIngestQueue"/>) and the worker that stores it in batches.
    /// Call after <see cref="ITagReadingRepository"/> is registered (in-memory or PostgreSQL).
    /// </summary>
    public static IServiceCollection AddHistorianIngest(
        this IServiceCollection services,
        Action<HistorianIngestOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new HistorianIngestOptions();
        configure?.Invoke(options);
        options.Validate();

        services.AddSingleton(options);
        services.AddSingleton<ChannelTelemetryIngestQueue>();
        services.AddSingleton<ITelemetryIngestQueue>(provider => provider.GetRequiredService<ChannelTelemetryIngestQueue>());
        services.AddHostedService<HistorianIngestWorker>();
        return services;
    }
}

