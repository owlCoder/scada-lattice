using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Infrastructure.HMI.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Configuration;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;

namespace ScadaLattice.HmiTests.Infrastructure.Registration;

public sealed class HmiServiceCollectionExtensionsTests
{
    [Fact]
    public void Add_postgres_repository_registers_scoped_repository_and_unit_of_work()
    {
        var services = new ServiceCollection();
        services.AddPostgresHmiRepository(
            "Host=localhost;Database=hmi-tests;Username=hmi-tests;Password=test-only");

        using var provider = services.BuildServiceProvider();
        using var firstScope = provider.CreateScope();
        using var secondScope = provider.CreateScope();

        var repository = firstScope.ServiceProvider.GetRequiredService<IHmiRepository>();
        var concreteRepository = firstScope.ServiceProvider.GetRequiredService<HmiRepository>();
        var unitOfWork = firstScope.ServiceProvider.GetRequiredService<IHmiUnitOfWork>();

        Assert.Same(repository, concreteRepository);
        Assert.IsType<HmiUnitOfWork>(unitOfWork);
        Assert.NotSame(
            repository,
            secondScope.ServiceProvider.GetRequiredService<IHmiRepository>());
    }

    [Fact]
    public void Add_postgres_repository_rejects_empty_connection_string()
    {
        var services = new ServiceCollection();

        Assert.Throws<ArgumentException>(() =>
            services.AddPostgresHmiRepository(" "));
    }
}
