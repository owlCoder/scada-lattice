using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.Datasets;

public static class DatasetServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory dataset repository (SC-11). The store also takes part in the in-memory unit of work,
    /// so a failed import rolls back its dataset together with its tags.
    /// </summary>
    public static IServiceCollection AddInMemoryDatasetRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<InMemoryDatasetStore>();
        services.AddSingleton<IInMemoryTransactionParticipant>(provider => provider.GetRequiredService<InMemoryDatasetStore>());
        services.AddSingleton<IDatasetRepository, InMemoryDatasetRepository>();
        return services;
    }

    /// <summary>
    /// Registers dataset import (SC-11): the CSV reader, the file store under <paramref name="storageRoot"/>, the
    /// tag registrar and the import handler. The host also registers a project repository, a tag registry, a dataset
    /// repository and a <see cref="TimeProvider"/>.
    /// </summary>
    public static IServiceCollection AddDatasetImport(this IServiceCollection services, string storageRoot)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
        services.AddSingleton<IDatasetRowReader, CsvDatasetRowReader>();
        services.AddSingleton<IDatasetFileStore>(_ => new LocalDatasetFileStore(storageRoot));

        // Scoped, so they also fit a future scoped (database) registry and unit of work.
        services.TryAddScoped<DatasetTagRegistrar>();
        services.TryAddScoped<ImportDatasetHandler>();
        services.TryAddScoped<DatasetQueries>();
        return services;
    }

    /// <summary>
    /// Registers dataset replay (SC-11): one <see cref="DatasetReplayService"/> for the whole application, and the
    /// in-memory sink that keeps the last reading of every tag. Call <see cref="AddDatasetImport"/> first; the host
    /// also ticks the service, for example with a background service.
    /// </summary>
    /// <remarks>
    /// The service is a singleton because it holds the running replays, so everything it reads must be a singleton
    /// too. That is true of the in-memory dataset repository and tag registry, so this belongs to the in-memory
    /// branch only, next to <see cref="AddInMemoryDatasetRepository"/>.
    /// </remarks>
    public static IServiceCollection AddDatasetReplay(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton<InMemoryDatasetReadingSink>();
        services.TryAddSingleton<IDatasetReadingSink>(provider => provider.GetRequiredService<InMemoryDatasetReadingSink>());
        services.TryAddSingleton<IDatasetReadingView>(provider => provider.GetRequiredService<InMemoryDatasetReadingSink>());
        services.TryAddSingleton<DatasetReplayService>();
        return services;
    }
}
