using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Transfer;

/// <summary>
/// The instances section inside the SC-01 export, import and copy use cases, together with the tags section
/// of SC-04, composed the way the in-memory branch of Program.cs composes them.
/// </summary>
public class InstancesTransferFlowTests
{
    private const string User = "engineer-1";

    [Fact]
    public async Task ExportThenImport_CreatesTheSameInstancesUnderNewIds_WithTheirTags()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var instances = services.GetRequiredService<ISimulatorInstanceRepository>();
        var tags = services.GetRequiredService<ITagRegistry>();
        var source = await CreateProject(services, "Postrojenje A");
        var first = await Register(services, source, "tank-01", capacity: 10);
        var second = await Register(services, source, "tank-02", capacity: 20);

        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(source));
        var imported = await services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1"));

        var copies = await instances.ListAsync(imported.ProjectId);
        Assert.Equal(new[] { "tank-01", "tank-02" }, copies.Select(instance => instance.Name));
        Assert.Equal(new[] { 10d, 20d }, copies.Select(instance => instance.Parameters[TankModelFactory.CapacityM3]));
        Assert.All(copies, instance => Assert.Equal(InstanceState.Ready, instance.State));
        Assert.Empty(copies.Select(instance => instance.Id).Intersect(new[] { first, second }));

        // Every imported tag points to an imported instance, and each instance has both tank tags.
        var importedTags = await tags.ListAsync(imported.ProjectId);
        Assert.Equal(4, importedTags.Count);
        foreach (var copy in copies)
        {
            var ownTags = await tags.ListAsync(imported.ProjectId, copy.Id);
            Assert.Equal(
                new[] { TankModelFactory.LevelTag, TankModelFactory.PumpEnabledTag },
                ownTags.Select(tag => tag.Key).Order(StringComparer.Ordinal));
        }

        // The source project is untouched.
        Assert.Equal(new[] { first, second }, (await instances.ListAsync(source)).Select(instance => instance.Id));
        Assert.Equal(4, (await tags.ListAsync(source)).Count);
    }

    [Fact]
    public async Task ExportFile_HasTheInstancesSectionBeforeTheTagsSection()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var source = await CreateProject(services, "Postrojenje A");
        await Register(services, source, "tank-01", capacity: 10);

        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(source));

        using var document = JsonDocument.Parse(file.Content);
        var sections = document.RootElement.GetProperty("sections").EnumerateArray()
            .Select(section => section.GetProperty("name").GetString());
        Assert.Equal(new[] { "instances", "tags" }, sections);
    }

    [Fact]
    public async Task Copy_CopiesInstancesWithTheirTags()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var instances = services.GetRequiredService<ISimulatorInstanceRepository>();
        var tags = services.GetRequiredService<ITagRegistry>();
        var source = await CreateProject(services, "Postrojenje A");
        var original = await Register(services, source, "tank-01", capacity: 10);

        var copy = await services.GetRequiredService<CopyProjectHandler>()
            .HandleAsync(new CopyProjectCommand(source, "Kopija A", "copy-1"));

        var copied = Assert.Single(await instances.ListAsync(copy.ProjectId));
        Assert.Equal("tank-01", copied.Name);
        Assert.NotEqual(original, copied.Id);
        Assert.Equal(2, (await tags.ListAsync(copy.ProjectId, copied.Id)).Count);
        Assert.Single(await instances.ListAsync(source));
    }

    [Fact]
    public async Task ImportedInstance_CanBeRemovedTogetherWithItsImportedTags()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var source = await CreateProject(services, "Postrojenje A");
        await Register(services, source, "tank-01", capacity: 10);
        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(source));
        var imported = await services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1"));
        var copy = Assert.Single(await services.GetRequiredService<ISimulatorInstanceRepository>().ListAsync(imported.ProjectId));

        var removed = await services.GetRequiredService<RemoveInstanceHandler>()
            .HandleAsync(new RemoveInstanceCommand(imported.ProjectId, copy.Id, User));

        Assert.Equal(2, removed.RemovedTagCount);
        Assert.Empty(await services.GetRequiredService<ITagRegistry>().ListAsync(imported.ProjectId));
        Assert.Equal(2, (await services.GetRequiredService<ITagRegistry>().ListAsync(source)).Count);
    }

    [Fact]
    public async Task FailingImport_LeavesNoProject_NoInstances_AndNoTags()
    {
        var failing = new FailingSection();
        using var provider = Build(failing);
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var source = await CreateProject(services, "Postrojenje A");
        await Register(services, source, "tank-01", capacity: 10);
        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(source));

        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1")));

        // The failing section ran last, so instances and tags were already written when the import failed.
        var attempted = failing.Destination!.Value;
        Assert.Null(await services.GetRequiredService<IProjectRepository>().GetAsync(attempted));
        Assert.Empty(await services.GetRequiredService<ISimulatorInstanceRepository>().ListAsync(attempted));
        Assert.Empty(await services.GetRequiredService<ITagRegistry>().ListAsync(attempted));
        Assert.Single(await services.GetRequiredService<ISimulatorInstanceRepository>().ListAsync(source));
    }

    [Fact]
    public async Task ImportFile_WithASimulatorThisInstallationLacks_IsRejected_AndCreatesNothing()
    {
        byte[] file;
        using (var exporting = Build())
        using (var scope = exporting.CreateScope())
        {
            var source = await CreateProject(scope.ServiceProvider, "Postrojenje A");
            await Register(scope.ServiceProvider, source, "tank-01", capacity: 10);
            file = (await scope.ServiceProvider.GetRequiredService<ExportProjectHandler>()
                .HandleAsync(new ExportProjectQuery(source))).Content;
        }

        using var importing = Build(withTank: false);
        using var importScope = importing.CreateScope();
        var services = importScope.ServiceProvider;

        var exception = await Assert.ThrowsAsync<SectionInvalidException>(() => services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file, Name: "Postrojenje B", IdempotencyKey: "import-1")));

        var error = Assert.Single(exception.Errors);
        Assert.Equal("instances", error.Section);
        Assert.Equal("$.instances[0].definitionId", error.Path);
        Assert.Empty(await services.GetRequiredService<IProjectRepository>().ListAsync());
    }

    [Fact]
    public void InstancesSection_NeedsTheInstanceStore_AndIsRegisteredOnce()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInstancesConfigSection());

        var services = new ServiceCollection();
        services.AddInMemorySimulatorRegistry();
        services.AddInstancesConfigSection();
        services.AddInstancesConfigSection();

        Assert.Single(services, descriptor => descriptor.ImplementationType == typeof(InstancesConfigSection));
    }

    private static ServiceProvider Build(FailingSection? failing = null, bool withTank = true)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICurrentUser>(new UserStub(User));
        services.AddSingleton<ICorrelationContext>(new CorrelationStub());
        services.AddInMemoryProjectRepository();
        services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
        services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();
        services.AddSingleton<IProjectAuditPort, DevelopmentProjectAuditPort>();
        services.AddInMemoryTagRegistry();
        if (withTank)
        {
            services.AddSingleton<ISimulatorModelFactory, TankModelFactory>();
        }

        services.AddInMemorySimulatorRegistry();

        // Instances before tags, as in the application.
        services.AddInstancesConfigSection();
        services.AddTagsConfigSection();
        if (failing is not null)
        {
            services.AddSingleton<IProjectConfigSection>(failing);
        }

        services.AddScoped<ProjectTransferService>();
        services.AddScoped<IProjectConfigurationCopyPort, ProjectConfigurationCopyService>();
        services.AddScoped<CreateProjectHandler>();
        services.AddScoped<CopyProjectHandler>();
        services.AddScoped<ExportProjectHandler>();
        services.AddScoped<ImportProjectHandler>();
        services.AddScoped<RegisterInstanceHandler>();
        services.AddScoped<RemoveInstanceHandler>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static async Task<Guid> CreateProject(IServiceProvider services, string name)
    {
        var result = await services.GetRequiredService<CreateProjectHandler>()
            .HandleAsync(new CreateProjectCommand(name, "create-" + name.Replace(' ', '-')));
        return result.ProjectId;
    }

    private static async Task<Guid> Register(IServiceProvider services, Guid projectId, string name, double capacity)
    {
        var parameters = new Dictionary<string, double>
        {
            [TankModelFactory.CapacityM3] = capacity,
            [TankModelFactory.InitialM3] = 4,
            [TankModelFactory.InflowM3PerS] = 0.1,
            [TankModelFactory.OutflowM3PerS] = 0.05
        };
        var result = await services.GetRequiredService<RegisterInstanceHandler>().HandleAsync(new RegisterInstanceCommand(
            projectId, "tank-model", name, parameters, RegisterInstanceHandler.SupportedSchemaVersion, User));
        return result.InstanceId;
    }

    /// <summary>A section registered after the others that fails on import and remembers where it was asked to write.</summary>
    private sealed class FailingSection : IProjectConfigSection
    {
        public Guid? Destination { get; private set; }

        public string Name => "failing";

        public string Version => "1.0";

        public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            Task.FromResult(JsonSerializer.SerializeToElement(new { }));

        public SectionManifest Describe(JsonElement data) => new(
            Array.Empty<ConfigReference>(), Array.Empty<ConfigReference>(), Array.Empty<Guid>(), Array.Empty<SectionIssue>());

        public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap, CancellationToken cancellationToken = default)
        {
            Destination = destinationProjectId;
            return Task.FromException(new InvalidOperationException("The section after tags failed."));
        }
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "instances-transfer-1";
    }
}