using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Infrastructure.Datasets;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;

namespace ScadaLattice.DatasetTests.Import;

public sealed class DatasetImportRegistrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "scada-lattice-registration-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void ImportHandler_CanBeResolved_WithTheInMemoryRepositories()
    {
        using var services = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddInMemoryProjectRepository()
            .AddInMemoryTagRegistry()
            .AddInMemoryDatasetRepository()
            .AddDatasetImport(_root)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        using var scope = services.CreateScope();

        Assert.NotNull(scope.ServiceProvider.GetRequiredService<ImportDatasetHandler>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
