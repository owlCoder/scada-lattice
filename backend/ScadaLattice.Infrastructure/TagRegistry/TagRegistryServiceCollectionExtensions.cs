using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.Infrastructure.TagRegistry;

/// <remarks>
/// Both registrations belong to the in-memory branch only, next to <c>AddInMemoryProjectRepository</c>.
/// There is no PostgreSQL tag registry yet (SC-04 member 4). With PostgreSQL project storage the in-memory tags would
/// not join the database transaction, so a failed import or copy would leave tags behind.
/// </remarks>
public static class TagRegistryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory tag registry under <see cref="ITagRegistry"/> and <see cref="ITagLookup"/> (one instance),
    /// and <see cref="SimulatorTagRegistrar"/>, which the SC-02 instance registration needs.
    /// The store joins the in-memory project unit of work, so tags written in a failed import, copy or instance
    /// registration are rolled back. In-memory branch only.
    /// </summary>
    public static IServiceCollection AddInMemoryTagRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<InMemoryTagStore>();
        services.AddSingleton<IInMemoryTransactionParticipant>(provider => provider.GetRequiredService<InMemoryTagStore>());
        services.AddSingleton<ITagRegistry, InMemoryTagRegistry>();
        services.AddSingleton<ITagLookup>(provider => provider.GetRequiredService<ITagRegistry>());

        // Scoped, so it also fits a future scoped (database) registry.
        services.TryAddScoped<SimulatorTagRegistrar>();
        return services;
    }

    /// <summary>
    /// Registers the "tags" section for project export, import and copy. Sections run in registration order:
    /// call this after the instance section (SC-02) and before the screen section (SC-05).
    /// An <see cref="ITagRegistry"/> must be registered first; today that is <see cref="AddInMemoryTagRegistry"/>,
    /// so this also belongs to the in-memory branch only. Registering the section twice has no effect.
    /// </summary>
    /// <exception cref="InvalidOperationException">No <see cref="ITagRegistry"/> is registered yet.</exception>
    public static IServiceCollection AddTagsConfigSection(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ITagRegistry)))
        {
            throw new InvalidOperationException(
                "AddTagsConfigSection needs an ITagRegistry. Call AddInMemoryTagRegistry before it.");
        }

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectConfigSection, TagsConfigSection>());
        return services;
    }
}
