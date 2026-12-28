using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.TagTests.Storage;

public sealed class PostgresTagRegistrationTests
{
    [Fact]
    public async Task The_registration_exposes_one_registry_per_scope_through_both_ports()
    {
        // No connection is opened: only the composition is checked.
        await using var provider = new ServiceCollection()
            .AddPostgresProjectRepository("Host=localhost;Database=unused;Username=unused")
            .AddPostgresTagRegistry()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await using var scope = provider.CreateAsyncScope();

        var registry = scope.ServiceProvider.GetRequiredService<ITagRegistry>();

        Assert.IsType<PostgresTagRegistry>(registry);
        Assert.Same(registry, scope.ServiceProvider.GetRequiredService<ITagLookup>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<SimulatorTagRegistrar>());
    }

    [Fact]
    public void The_registration_needs_the_project_database_first()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddPostgresTagRegistry());

        Assert.Contains("AddPostgresProjectRepository", exception.Message, StringComparison.Ordinal);
    }
}
