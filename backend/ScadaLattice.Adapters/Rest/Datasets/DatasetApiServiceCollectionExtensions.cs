using ScadaLattice.Application.Datasets;
using ScadaLattice.Infrastructure.Datasets;

namespace ScadaLattice.Adapters.Rest.Datasets;

public static class DatasetApiServiceCollectionExtensions
{
    /// <summary>
    /// Registers what <see cref="DatasetsController"/> needs (SC-11): the in-memory dataset repository, the import
    /// with its files under <paramref name="storageRoot"/>, the replays and the background service that ticks them.
    /// </summary>
    /// <remarks>
    /// The datasets, their tags and the replays live in memory, so this belongs to the in-memory branch, after
    /// <c>AddInMemoryProjectRepository</c> and <c>AddInMemoryTagRegistry</c>: the dataset store then joins the same
    /// unit of work, and a failed import rolls back its tags together with the dataset.
    /// </remarks>
    public static IServiceCollection AddDatasetApi(this IServiceCollection services, string storageRoot)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(storageRoot);
        services.AddInMemoryDatasetRepository();
        services.AddDatasetImport(storageRoot);
        services.AddDatasetReplay();
        services.AddScoped<DatasetAccess>();
        services.AddHostedService<DatasetReplayTicker>();
        return services;
    }
}