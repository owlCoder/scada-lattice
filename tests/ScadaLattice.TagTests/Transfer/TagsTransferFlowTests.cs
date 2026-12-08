using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;
using ScadaLattice.Application.AccessControl;

namespace ScadaLattice.TagTests.Transfer;

/// <summary>
/// The tags section inside the SC-01 use cases, composed as the Development branch of Program.cs composes them,
/// with the in-memory tag registry and <see cref="TagRegistryServiceCollectionExtensions.AddTagsConfigSection"/>.
/// </summary>
public class TagsTransferFlowTests
{
    [Fact]
    public async Task Export_then_import_creates_a_project_with_the_same_tags_under_new_ids()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<ITagRegistry>();
        var sourceProject = await CreateProjectAsync(services, "Postrojenje A");
        var originals = TagExamples.Tank(projectId: sourceProject);
        await registry.AddAsync(originals);

        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(sourceProject));
        var imported = await services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1"));

        Assert.Equal(1, imported.ConfigVersion);
        var tags = await registry.ListAsync(imported.ProjectId);
        Assert.Equal(originals.Select(tag => tag.Key).Order(StringComparer.Ordinal), tags.Select(tag => tag.Key));
        Assert.Empty(tags.Select(tag => tag.Id).Intersect(originals.Select(tag => tag.Id)));
        Assert.DoesNotContain(tags, tag => tag.SourceId == TagExamples.InstanceA);
        Assert.Equal(originals.OrderBy(tag => tag.Key, StringComparer.Ordinal), await registry.ListAsync(sourceProject));
    }

    [Fact]
    public async Task Repeating_an_import_with_the_same_key_does_not_duplicate_tags()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<ITagRegistry>();
        var sourceProject = await CreateProjectAsync(services, "Postrojenje A");
        await registry.AddAsync(TagExamples.Tank(projectId: sourceProject));
        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(sourceProject));
        var handler = services.GetRequiredService<ImportProjectHandler>();

        var first = await handler.HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1"));
        var second = await handler.HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1"));

        Assert.Equal(first.ProjectId, second.ProjectId);
        Assert.Equal(3, (await registry.ListAsync(first.ProjectId)).Count);
    }

    [Fact]
    public async Task Copying_a_project_copies_its_tags()
    {
        using var provider = Build();
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<ITagRegistry>();
        var sourceProject = await CreateProjectAsync(services, "Postrojenje A");
        var originals = TagExamples.Tank(projectId: sourceProject);
        await registry.AddAsync(originals);

        var copy = await services.GetRequiredService<CopyProjectHandler>()
            .HandleAsync(new CopyProjectCommand(sourceProject, "Kopija A", "copy-1"));

        var copied = await registry.ListAsync(copy.ProjectId);
        Assert.Equal(3, copied.Count);
        Assert.Empty(copied.Select(tag => tag.Id).Intersect(originals.Select(tag => tag.Id)));
        Assert.Equal(3, (await registry.ListAsync(sourceProject)).Count);
    }

    [Fact]
    public async Task A_failing_copy_leaves_neither_the_new_project_nor_its_tags()
    {
        using var provider = Build(withFailingSection: true);
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<ITagRegistry>();
        var sourceProject = await CreateProjectAsync(services, "Postrojenje A");
        await registry.AddAsync(TagExamples.Tank(projectId: sourceProject));

        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<CopyProjectHandler>()
            .HandleAsync(new CopyProjectCommand(sourceProject, "Kopija A", "copy-1")));

        var attempted = AttemptedDestination(services, sourceProject);
        var project = Assert.Single(await services.GetRequiredService<IProjectRepository>().ListAsync());
        Assert.Equal(sourceProject, project.Id);
        Assert.Empty(await registry.ListAsync(attempted));
        Assert.Equal(3, (await registry.ListAsync(sourceProject)).Count);
    }

    [Fact]
    public async Task A_failing_import_leaves_neither_a_project_nor_tags()
    {
        using var provider = Build(withFailingSection: true);
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        var registry = services.GetRequiredService<ITagRegistry>();
        var sourceProject = await CreateProjectAsync(services, "Postrojenje A");
        await registry.AddAsync(TagExamples.Tank(projectId: sourceProject));
        var file = await services.GetRequiredService<ExportProjectHandler>().HandleAsync(new ExportProjectQuery(sourceProject));

        await Assert.ThrowsAsync<InvalidOperationException>(() => services.GetRequiredService<ImportProjectHandler>()
            .HandleAsync(new ImportProjectCommand(file.Content, Name: "Postrojenje B", IdempotencyKey: "import-1")));

        var attempted = AttemptedDestination(services, sourceProject);
        Assert.Null(await services.GetRequiredService<IProjectRepository>().GetAsync(attempted));
        Assert.Single(await services.GetRequiredService<IProjectRepository>().ListAsync());
        Assert.Empty(await registry.ListAsync(attempted));
        Assert.Equal(3, (await registry.ListAsync(sourceProject)).Count);
    }

    private static ServiceProvider Build(bool withFailingSection = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ICurrentUser>(new UserStub("engineer-1"));
        services.AddSingleton<ICorrelationContext>(new CorrelationStub());
        services.AddInMemoryProjectRepository();
        services.AddSingleton<IProjectMembershipRepository, AcceptingMembershipRepository>();
        services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
        services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();
        services.AddSingleton<IProjectAuditPort, DevelopmentProjectAuditPort>();
        services.AddInMemoryTagRegistry();
        services.AddSingleton(provider => new RecordingTagRegistry(
            new InMemoryTagRegistry(provider.GetRequiredService<InMemoryTagStore>())));
        services.AddSingleton<ITagRegistry>(provider => provider.GetRequiredService<RecordingTagRegistry>());
        services.AddTagsConfigSection();
        if (withFailingSection)
        {
            services.AddScoped<IProjectConfigSection, FailingSection>();
        }

        services.AddScoped<ProjectTransferService>();
        services.AddScoped<IProjectConfigurationCopyPort, ProjectConfigurationCopyService>();
        services.AddScoped<CreateProjectHandler>();
        services.AddScoped<CopyProjectHandler>();
        services.AddScoped<ExportProjectHandler>();
        services.AddScoped<ImportProjectHandler>();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    private static async Task<Guid> CreateProjectAsync(IServiceProvider services, string name)
    {
        var result = await services.GetRequiredService<CreateProjectHandler>()
            .HandleAsync(new CreateProjectCommand(name, "create-" + name.Replace(' ', '-')));
        return result.ProjectId;
    }

    /// <summary>The project the failed transfer wrote tags into before it was rolled back.</summary>
    private static Guid AttemptedDestination(IServiceProvider services, Guid sourceProject) =>
        Assert.Single(services.GetRequiredService<RecordingTagRegistry>().AddedTo, id => id != sourceProject);
}
