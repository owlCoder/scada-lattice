using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.Infrastructure.TagRegistry;

/// <remarks>
/// This registration belongs to the in-memory branch only, next to <c>AddInMemoryProjectRepository</c>.
/// There is no PostgreSQL tag registry yet (SC-04 member 4). With PostgreSQL project storage the in-memory tags would
/// not join the database transaction, so a failed import or copy would leave tags behind.
/// </remarks>
public static class TagRegistryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory tag registry under <see cref="ITagRegistry"/> and <see cref="ITagLookup"/> (one instance).
    /// The store joins the in-memory project unit of work, so tags written in a failed import or copy are rolled back.
    /// In-memory branch only.
    /// </summary>
    public static IServiceCollection AddInMemoryTagRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<InMemoryTagStore>();
        services.AddSingleton<IInMemoryTransactionParticipant>(provider => provider.GetRequiredService<InMemoryTagStore>());
        services.AddSingleton<ITagRegistry, InMemoryTagRegistry>();
        services.AddSingleton<ITagLookup>(provider => provider.GetRequiredService<ITagRegistry>());
        return services;
    }
}
