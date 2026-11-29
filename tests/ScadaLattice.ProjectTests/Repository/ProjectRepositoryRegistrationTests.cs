using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.ProjectTests.Repository;

public class ProjectRepositoryRegistrationTests
{
    [Fact]
    public void In_memory_registration_exposes_the_project_ports()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        using var provider = services.BuildServiceProvider();

        Assert.IsType<InMemoryProjectRepository>(provider.GetRequiredService<IProjectRepository>());
        Assert.IsType<InMemoryUnitOfWork>(provider.GetRequiredService<IUnitOfWork>());
        Assert.IsType<ProjectLookup>(provider.GetRequiredService<IProjectLookup>());
    }

    [Fact]
    public void Postgres_registration_exposes_the_project_ports()
    {
        var services = new ServiceCollection();
        services.AddPostgresProjectRepository(
            "Host=localhost;Port=5432;Database=scadalattice;Username=scadalattice;Password=change_me");
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        Assert.IsType<PostgresProjectRepository>(scope.ServiceProvider.GetRequiredService<IProjectRepository>());
        Assert.IsType<PostgresUnitOfWork>(scope.ServiceProvider.GetRequiredService<IUnitOfWork>());
        Assert.IsType<ProjectLookup>(scope.ServiceProvider.GetRequiredService<IProjectLookup>());
    }
}
