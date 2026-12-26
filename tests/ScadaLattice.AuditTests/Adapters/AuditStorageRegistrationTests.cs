using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ScadaLattice.Adapters.Audit;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;
using ScadaLattice.Infrastructure.AuditRepository.Postgres;

namespace ScadaLattice.AuditTests.Adapters;

/// <summary>Audit:Storage chooses the audit store. No database is opened here, only the registration is checked.</summary>
public sealed class AuditStorageRegistrationTests
{
    // Connection strings without a password: they are only read, never used to connect.
    private const string AuditConnection = "Host=audit-db;Database=audit;Username=scadalattice";
    private const string ProjectsConnection = "Host=projects-db;Database=projects;Username=scadalattice";

    [Fact]
    public void Development_uses_the_in_memory_store_by_default()
    {
        using var provider = Build(Environments.Development, new());

        Assert.IsType<InMemoryAuditEventRepository>(provider.GetRequiredService<IAuditEventRepository>());
        Assert.IsType<ProjectAuditPortAdapter>(provider.GetRequiredService<IProjectAuditPort>());
    }

    [Fact]
    public void Production_uses_postgres_by_default()
    {
        using var provider = Build(Environments.Production, new() { ["ConnectionStrings:Audit"] = AuditConnection });

        Assert.IsType<PostgresAuditEventRepository>(provider.GetRequiredService<IAuditEventRepository>());
        Assert.IsType<ProjectAuditPortAdapter>(provider.GetRequiredService<IProjectAuditPort>());
        Assert.Equal(AuditConnection, ConnectionStringOf(provider));
    }

    [Fact]
    public void Storage_name_is_case_insensitive()
    {
        using var provider = Build(Environments.Development, new()
        {
            [AuditStorageServiceCollectionExtensions.StorageKey] = "postgres",
            ["ConnectionStrings:Audit"] = AuditConnection
        });

        Assert.IsType<PostgresAuditEventRepository>(provider.GetRequiredService<IAuditEventRepository>());
    }

    [Fact]
    public void Audit_connection_wins_over_the_project_connection()
    {
        using var provider = Build(Environments.Production, new()
        {
            ["ConnectionStrings:Audit"] = AuditConnection,
            ["ConnectionStrings:Projects"] = ProjectsConnection
        });

        Assert.Equal(AuditConnection, ConnectionStringOf(provider));
    }

    [Fact]
    public void Audit_connection_can_come_from_the_environment_variable()
    {
        using var provider = Build(Environments.Production, new()
        {
            ["SCADALATTICE_AUDIT_CONNECTION"] = AuditConnection,
            ["ConnectionStrings:Projects"] = ProjectsConnection
        });

        Assert.Equal(AuditConnection, ConnectionStringOf(provider));
    }

    [Theory]
    [InlineData("ConnectionStrings:Projects")]
    [InlineData("SCADALATTICE_PROJECTS_CONNECTION")]
    public void Without_an_audit_connection_the_project_database_is_used(string key)
    {
        using var provider = Build(Environments.Production, new() { [key] = ProjectsConnection });

        Assert.Equal(ProjectsConnection, ConnectionStringOf(provider));
    }

    [Fact]
    public void In_memory_store_is_refused_outside_development()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Build(Environments.Production, new()
        {
            [AuditStorageServiceCollectionExtensions.StorageKey] = "InMemory"
        }));

        Assert.Contains("only in Development", error.Message);
    }

    [Fact]
    public void Postgres_without_any_connection_string_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Build(Environments.Development, new()
        {
            [AuditStorageServiceCollectionExtensions.StorageKey] = "Postgres"
        }));

        Assert.Contains("ConnectionStrings:Audit", error.Message);
    }

    [Theory]
    [InlineData("Sqlite")]
    [InlineData("")]
    public void Unknown_storage_is_refused(string storage)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Build(Environments.Development, new()
        {
            [AuditStorageServiceCollectionExtensions.StorageKey] = storage
        }));

        Assert.Contains("InMemory or Postgres", error.Message);
    }

    private static ServiceProvider Build(string environmentName, Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddAuditStorage(configuration, new TestEnvironment(environmentName));
        return services.BuildServiceProvider();
    }

    private static string? ConnectionStringOf(IServiceProvider provider)
    {
        using var context = provider.GetRequiredService<IDbContextFactory<AuditDbContext>>().CreateDbContext();
        return context.Database.GetConnectionString();
    }

    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "ScadaLattice.Adapters";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
