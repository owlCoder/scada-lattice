using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectConfigurationCopyServiceTests
{
    [Fact]
    public async Task Copy_moves_sections_into_the_destination_with_new_identifiers_and_kept_links()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        var destination = await context.SeedAsync("Kopija A");
        var (itemId, linkId) = context.AddData(source.Id, "Pumpa");

        await context.Service.CopyAsync(source.Id, destination.Id);

        var item = Assert.Single(context.Store.Items, item => item.ProjectId == destination.Id);
        var link = Assert.Single(context.Store.Links, link => link.ProjectId == destination.Id);
        Assert.NotEqual(itemId, item.Id);
        Assert.NotEqual(linkId, link.Id);
        Assert.Equal("Pumpa", item.Label);
        Assert.Equal(item.Id, link.ItemId);
    }

    [Fact]
    public async Task Copy_does_not_change_the_source_data_or_either_configuration_version()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        var destination = await context.SeedAsync("Kopija A");
        var (itemId, _) = context.AddData(source.Id, "Pumpa");

        await context.Service.CopyAsync(source.Id, destination.Id);

        Assert.Equal(itemId, Assert.Single(context.Store.Items, item => item.ProjectId == source.Id).Id);
        Assert.Equal(itemId, Assert.Single(context.Store.Links, link => link.ProjectId == source.Id).ItemId);
        Assert.Equal(1, (await context.Repository.GetAsync(source.Id))!.ConfigVersion);
        Assert.Equal(1, (await context.Repository.GetAsync(destination.Id))!.ConfigVersion);
    }

    [Fact]
    public async Task A_missing_source_or_destination_is_reported_without_writing()
    {
        var context = new TestContext();
        var existing = await context.SeedAsync("Postrojenje A");
        context.AddData(existing.Id, "Pumpa");

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Service.CopyAsync(Guid.NewGuid(), existing.Id));
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Service.CopyAsync(existing.Id, Guid.NewGuid()));
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Service.CopyAsync(Guid.Empty, existing.Id));

        Assert.Empty(context.Store.ImportOrder);
    }

    [Fact]
    public async Task Copying_a_project_into_itself_is_rejected()
    {
        var context = new TestContext();
        var project = await context.SeedAsync("Postrojenje A");

        await Assert.ThrowsAsync<ArgumentException>(() => context.Service.CopyAsync(project.Id, project.Id));

        Assert.Empty(context.Store.ImportOrder);
    }

    [Fact]
    public async Task A_section_failure_is_reported_to_the_caller()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        var destination = await context.SeedAsync("Kopija A");
        context.AddData(source.Id, "Pumpa");
        context.Links.FailOnImport = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.CopyAsync(source.Id, destination.Id));
    }

    [Fact]
    public async Task Copy_project_use_case_copies_sections_through_the_registered_service()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        context.AddData(source.Id, "Pumpa");

        var result = await context.CopyHandler().HandleAsync(new CopyProjectCommand(source.Id, "Kopija projekta", "copy-key-1"));

        var item = Assert.Single(context.Store.Items, item => item.ProjectId == result.ProjectId);
        Assert.Equal(item.Id, Assert.Single(context.Store.Links, link => link.ProjectId == result.ProjectId).ItemId);
        Assert.Equal(1, result.ConfigVersion);
        Assert.Equal(2, (await context.Repository.ListAsync()).Count);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.copy", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
    }

    [Fact]
    public async Task A_failure_in_the_last_section_during_copy_removes_the_new_project_and_earlier_sections()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        context.AddData(source.Id, "Pumpa");
        var handler = context.CopyHandler();
        var command = new CopyProjectCommand(source.Id, "Kopija projekta", "copy-key-1");
        context.Links.FailOnImport = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(command));

        Assert.Equal(source.Id, Assert.Single(await context.Repository.ListAsync()).Id);
        Assert.All(context.Store.Items, item => Assert.Equal(source.Id, item.ProjectId));
        Assert.All(context.Store.Links, link => Assert.Equal(source.Id, link.ProjectId));
        Assert.Single(context.Store.Items);
        context.Links.FailOnImport = false;
        var retry = await handler.HandleAsync(command);
        Assert.NotNull(await context.Repository.GetAsync(retry.ProjectId));
        Assert.Single(context.Store.Links, link => link.ProjectId == retry.ProjectId);
    }

    [Fact]
    public async Task A_rejected_transfer_is_audited_as_a_failed_copy_without_creating_a_project()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        context.Store.Items.Add(new TestItem(source.Id, Guid.NewGuid(), " "));

        var error = await Assert.ThrowsAsync<SectionInvalidException>(() =>
            context.CopyHandler().HandleAsync(new CopyProjectCommand(source.Id, "Kopija projekta", "copy-key-1")));

        Assert.Equal("items", Assert.Single(error.Errors).Section);
        Assert.Equal(source.Id, Assert.Single(await context.Repository.ListAsync()).Id);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.copy", audit.Action);
        Assert.Equal("FAILED", audit.Outcome);
        Assert.Equal("SECTION_INVALID", audit.Reason);
        Assert.Equal(source.Id, audit.ResourceId);
    }

    [Fact]
    public async Task Replaying_a_copy_request_does_not_transfer_the_sections_again()
    {
        var context = new TestContext();
        var source = await context.SeedAsync("Postrojenje A");
        context.AddData(source.Id, "Pumpa");
        var handler = context.CopyHandler();
        var command = new CopyProjectCommand(source.Id, "Kopija projekta", "copy-key-1");

        var first = await handler.HandleAsync(command);
        var replay = await handler.HandleAsync(command);

        Assert.Equal(first, replay);
        Assert.Single(context.Store.Items, item => item.ProjectId == first.ProjectId);
        Assert.Equal(new[] { "items", "links" }, context.Store.ImportOrder);
    }

    private sealed class TestContext
    {
        private readonly InMemoryProjectStore _projects = new();

        public TestContext()
        {
            Repository = new InMemoryProjectRepository(_projects);
            Items = new ItemsSection(Store);
            Links = new LinksSection(Store);
            Service = new ProjectConfigurationCopyService(
                Repository,
                new ProjectTransferService(new IProjectConfigSection[] { Items, Links }, TimeProvider.System));
        }

        public TestSectionStore Store { get; } = new();

        public ItemsSection Items { get; }

        public LinksSection Links { get; }

        public InMemoryProjectRepository Repository { get; }

        public ProjectConfigurationCopyService Service { get; }

        public DevelopmentProjectAuditPort Audit { get; } = new();

        public async Task<ScadaProject> SeedAsync(string name)
        {
            var project = ProjectExamples.Create(name: name);
            await Repository.SaveAsync(project, 0);
            return project;
        }

        public (Guid ItemId, Guid LinkId) AddData(Guid projectId, string label)
        {
            var itemId = Guid.NewGuid();
            var linkId = Guid.NewGuid();
            Store.Items.Add(new TestItem(projectId, itemId, label));
            Store.Links.Add(new TestLink(projectId, linkId, itemId));
            return (itemId, linkId);
        }

        public CopyProjectHandler CopyHandler() => new(
            Repository,
            new UserStub(),
            new DevelopmentProjectAuthorizationPort(),
            Audit,
            new CorrelationStub(),
            TimeProvider.System,
            new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(_projects, new IInMemoryTransactionParticipant[] { Store })),
            new AcceptingMembershipRepository(),
            Service);
    }

    private sealed class UserStub : ICurrentUser
    {
        public string UserId => "copy-user";
    }

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "copy-request-1";
    }
}
