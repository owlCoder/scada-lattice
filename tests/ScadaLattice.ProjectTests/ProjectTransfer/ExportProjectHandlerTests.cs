using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.ProjectTransfer;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ExportProjectHandlerTests
{
    [Fact]
    public async Task Export_returns_a_readable_file_with_the_project_and_its_sections()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();
        var itemId = Guid.NewGuid();
        context.Store.Items.Add(new TestItem(project.Id, itemId, "Pumpa"));
        context.Store.Links.Add(new TestLink(project.Id, Guid.NewGuid(), itemId));

        var result = await context.Handler.HandleAsync(new ExportProjectQuery(project.Id));

        Assert.Equal($"project-{project.Id:D}.json", result.FileName);
        var document = ProjectExportDocumentReader.Read(result.Content);
        Assert.Equal(new ProjectExportSource(project.Id, project.Name, project.ConfigVersion), document.Source);
        Assert.Equal(new[] { "items", "links" }, document.Sections.Select(section => section.Name));
        Assert.Equal(
            itemId.ToString(),
            document.Sections[0].Data.GetProperty("items")[0].GetProperty("id").GetString());
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.export", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal(project.Id, audit.ResourceId);
        Assert.Equal("exporter-1", audit.ActorId);
        Assert.Equal("export-request-1", audit.CorrelationId);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
    }

    [Fact]
    public async Task Export_checks_read_and_export_permissions_for_the_project()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();

        await context.Handler.HandleAsync(new ExportProjectQuery(project.Id));

        Assert.Equal(
            new[] { (ProjectAction.Read, (Guid?)project.Id), (ProjectAction.Export, (Guid?)project.Id) },
            context.Authorization.Calls.Select(call => (call.Action, call.ProjectId)));
    }

    [Fact]
    public async Task Export_does_not_change_the_project()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();

        await context.Handler.HandleAsync(new ExportProjectQuery(project.Id));

        var stored = await context.Repository.GetAsync(project.Id);
        Assert.NotNull(stored);
        Assert.Equal(1, stored.ConfigVersion);
        Assert.Equal(project.UpdatedAt, stored.UpdatedAt);
    }

    [Fact]
    public async Task An_invisible_project_returns_not_found_without_exporting_its_data()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();
        context.Store.Items.Add(new TestItem(project.Id, Guid.NewGuid(), "Pumpa"));
        context.Authorization.Denied = ProjectAction.Read;

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Handler.HandleAsync(new ExportProjectQuery(project.Id)));

        Assert.Equal(0, context.Items.Exports);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("DENIED", audit.Outcome);
        Assert.Equal("FORBIDDEN", audit.Reason);
    }

    [Fact]
    public async Task A_visible_project_without_export_permission_returns_forbidden()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();
        context.Authorization.Denied = ProjectAction.Export;

        await Assert.ThrowsAsync<ForbiddenException>(() => context.Handler.HandleAsync(new ExportProjectQuery(project.Id)));

        Assert.Equal(0, context.Items.Exports);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("DENIED", audit.Outcome);
        Assert.Equal(project.Id, audit.ResourceId);
    }

    [Fact]
    public async Task Anonymous_request_is_rejected_without_checking_permissions()
    {
        var context = new TestContext(userId: null);
        var project = await context.SeedAsync();

        await Assert.ThrowsAsync<UnauthenticatedException>(() => context.Handler.HandleAsync(new ExportProjectQuery(project.Id)));

        Assert.Empty(context.Authorization.Calls);
        Assert.Equal(0, context.Items.Exports);
        Assert.Equal("UNAUTHENTICATED", Assert.Single(context.Audit.Events).Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_missing_or_empty_project_identifier_returns_not_found(bool emptyIdentifier)
    {
        var context = new TestContext();
        var id = emptyIdentifier ? Guid.Empty : Guid.NewGuid();

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Handler.HandleAsync(new ExportProjectQuery(id)));

        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("FAILED", audit.Outcome);
        Assert.Equal("PROJECT_NOT_FOUND", audit.Reason);
    }

    [Fact]
    public async Task Authorization_service_failure_is_not_disguised_as_a_missing_project()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();
        var failure = new InvalidOperationException("Authorization unavailable.");
        context.Authorization.Failure = failure;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Handler.HandleAsync(new ExportProjectQuery(project.Id)));

        Assert.Same(failure, actual);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task Controller_returns_the_export_as_a_json_file_download()
    {
        var context = new TestContext();
        var project = await context.SeedAsync();

        var action = await new ProjectTransferController().ExportAsync(project.Id, context.Handler, CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(action);
        Assert.Equal("application/json", file.ContentType);
        Assert.Equal($"project-{project.Id:D}.json", file.FileDownloadName);
        Assert.Equal(project.Id, ProjectExportDocumentReader.Read(file.FileContents).Source.ProjectId);
    }

    private sealed class TestContext
    {
        public TestContext(string? userId = "exporter-1")
        {
            Repository = new InMemoryProjectRepository(new InMemoryProjectStore());
            Items = new CountingItemsSection(Store);
            var transfer = new ProjectTransferService(
                new IProjectConfigSection[] { Items, new LinksSection(Store) },
                TimeProvider.System);
            Handler = new ExportProjectHandler(
                Repository, new UserStub(userId), Authorization, Audit, new CorrelationStub(), TimeProvider.System, transfer);
        }

        public TestSectionStore Store { get; } = new();

        public CountingItemsSection Items { get; }

        public InMemoryProjectRepository Repository { get; }

        public AuthorizationStub Authorization { get; } = new();

        public DevelopmentProjectAuditPort Audit { get; } = new();

        public ExportProjectHandler Handler { get; }

        public async Task<ScadaProject> SeedAsync()
        {
            var project = ProjectExamples.Create();
            await Repository.SaveAsync(project, 0);
            return project;
        }
    }

    private sealed class CountingItemsSection : IProjectConfigSection
    {
        private readonly ItemsSection _inner;

        public CountingItemsSection(TestSectionStore store) => _inner = new ItemsSection(store);

        public int Exports { get; private set; }

        public string Name => _inner.Name;

        public string Version => _inner.Version;

        public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default)
        {
            Exports++;
            return _inner.ExportAsync(projectId, cancellationToken);
        }

        public SectionManifest Describe(JsonElement data) => _inner.Describe(data);

        public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap,
            CancellationToken cancellationToken = default) =>
            _inner.ImportAsync(destinationProjectId, data, idMap, cancellationToken);
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "export-request-1";
    }

    private sealed class AuthorizationStub : IProjectAuthorizationPort
    {
        public List<(ProjectAction Action, Guid? ProjectId)> Calls { get; } = new();

        public ProjectAction? Denied { get; set; }

        public Exception? Failure { get; set; }

        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException<bool>(Failure);
            }

            Calls.Add((action, projectId));
            return Task.FromResult(action != Denied);
        }
    }
}
