using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectTransferServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Export_then_import_through_a_file_gives_new_identifiers_and_keeps_links()
    {
        var context = new TestContext();
        var (itemId, linkId) = context.AddSourceData("Pumpa");

        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var document = ProjectExportDocumentReader.Read(ProjectExportDocumentWriter.Write(snapshot));
        var destination = Guid.NewGuid();
        await context.Service.ImportAsync(document, destination);

        var item = Assert.Single(context.Store.Items, item => item.ProjectId == destination);
        var link = Assert.Single(context.Store.Links, link => link.ProjectId == destination);
        Assert.NotEqual(itemId, item.Id);
        Assert.NotEqual(linkId, link.Id);
        Assert.Equal("Pumpa", item.Label);
        Assert.Equal(item.Id, link.ItemId);
    }

    [Fact]
    public async Task Import_leaves_the_source_project_data_unchanged()
    {
        var context = new TestContext();
        var (itemId, linkId) = context.AddSourceData("Pumpa");
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);

        await context.Service.ImportAsync(snapshot, Guid.NewGuid());

        var item = Assert.Single(context.Store.Items, item => item.ProjectId == context.Source.Id);
        var link = Assert.Single(context.Store.Links, link => link.ProjectId == context.Source.Id);
        Assert.Equal(itemId, item.Id);
        Assert.Equal(linkId, link.Id);
        Assert.Equal(itemId, link.ItemId);
    }

    [Fact]
    public async Task Two_imports_of_the_same_document_get_independent_identifiers()
    {
        var context = new TestContext();
        context.AddSourceData("Pumpa");
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await context.Service.ImportAsync(snapshot, first);
        await context.Service.ImportAsync(snapshot, second);

        var firstItem = Assert.Single(context.Store.Items, item => item.ProjectId == first);
        var secondItem = Assert.Single(context.Store.Items, item => item.ProjectId == second);
        Assert.NotEqual(firstItem.Id, secondItem.Id);
        Assert.Equal(secondItem.Id, Assert.Single(context.Store.Links, link => link.ProjectId == second).ItemId);
    }

    [Fact]
    public async Task Snapshot_describes_the_source_project_in_the_current_format()
    {
        var context = new TestContext();
        context.Source.RecordConfigurationChange(1, "engineer-1", ProjectExamples.CreatedAt.AddMinutes(1));

        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);

        Assert.Equal(ProjectExportFormat.Name, snapshot.Format);
        Assert.Equal(ProjectExportFormat.CurrentSchemaVersion, snapshot.SchemaVersion);
        Assert.Equal(Now, snapshot.ExportedAt);
        Assert.Equal(new ProjectExportSource(context.Source.Id, context.Source.Name, 2), snapshot.Source);
        Assert.Equal(new[] { "items", "links" }, snapshot.Sections.Select(section => section.Name));
    }

    [Fact]
    public async Task Sections_are_imported_in_registration_order_regardless_of_document_order()
    {
        var context = new TestContext();
        context.AddSourceData("Pumpa");
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var reversed = snapshot with { Sections = snapshot.Sections.Reverse().ToList() };

        await context.Service.ImportAsync(reversed, Guid.NewGuid());

        Assert.Equal(new[] { "items", "links" }, context.Store.ImportOrder);
    }

    [Fact]
    public async Task A_section_missing_from_the_document_is_imported_as_empty()
    {
        var context = new TestContext();
        context.AddSourceData("Pumpa");
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var onlyItems = snapshot with { Sections = snapshot.Sections.Where(section => section.Name == "items").ToList() };
        var destination = Guid.NewGuid();

        await context.Service.ImportAsync(onlyItems, destination);

        Assert.Single(context.Store.Items, item => item.ProjectId == destination);
        Assert.DoesNotContain(context.Store.Links, link => link.ProjectId == destination);
    }

    [Fact]
    public async Task An_unknown_section_is_rejected_without_writing()
    {
        var context = new TestContext();
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var withUnknown = snapshot with
        {
            Sections = snapshot.Sections.Append(new ProjectExportSection("alarms", "1.0", Json("{}"))).ToList()
        };

        var error = await Assert.ThrowsAsync<UnknownSectionException>(() => context.Service.ImportAsync(withUnknown, Guid.NewGuid()));

        Assert.Equal("UNKNOWN_SECTION", error.Code);
        Assert.Equal("$.sections[2]", error.SectionPath);
        context.AssertNothingImported();
    }

    [Fact]
    public async Task A_section_with_an_unsupported_version_is_rejected_without_writing()
    {
        var context = new TestContext();
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        var sections = snapshot.Sections.ToList();
        sections[1] = sections[1] with { Version = "2.0" };

        var error = await Assert.ThrowsAsync<UnknownSectionException>(() =>
            context.Service.ImportAsync(snapshot with { Sections = sections }, Guid.NewGuid()));

        Assert.Equal("$.sections[1]", error.SectionPath);
        context.AssertNothingImported();
    }

    [Fact]
    public async Task Section_content_problems_are_all_reported_with_section_and_path()
    {
        var context = new TestContext();
        var document = context.Document(
            items: """{ "items": [ { "id": "x" }, { "id": "8a5e2f0c-1111-4a2b-9c3d-000000000001" } ] }""",
            links: """{ "links": [] }""");

        var error = await Assert.ThrowsAsync<SectionInvalidException>(() => context.Service.ImportAsync(document, Guid.NewGuid()));

        Assert.Equal("SECTION_INVALID", error.Code);
        Assert.Equal(
            new[] { ("items", "$.items[0].id"), ("items", "$.items[1].label") },
            error.Errors.Select(item => (item.Section, item.Path)));
        context.AssertNothingImported();
    }

    [Fact]
    public async Task An_element_declared_twice_is_rejected()
    {
        var context = new TestContext();
        var id = Guid.NewGuid();
        var document = context.Document(
            items: $$"""{ "items": [ { "id": "{{id}}", "label": "A" }, { "id": "{{id}}", "label": "B" } ] }""",
            links: """{ "links": [] }""");

        var error = await Assert.ThrowsAsync<SectionInvalidException>(() => context.Service.ImportAsync(document, Guid.NewGuid()));

        Assert.Equal("items", Assert.Single(error.Errors).Section);
        context.AssertNothingImported();
    }

    [Fact]
    public async Task A_reference_to_another_project_is_rejected_without_writing()
    {
        var context = new TestContext();
        var itemId = Guid.NewGuid();
        var document = context.Document(
            items: $$"""{ "items": [ { "id": "{{itemId}}", "label": "Pumpa" } ] }""",
            links: $$"""{ "links": [ { "id": "{{Guid.NewGuid()}}", "itemId": "{{itemId}}", "projectId": "{{Guid.NewGuid()}}" } ] }""");

        var error = await Assert.ThrowsAsync<ForeignProjectReferenceException>(() => context.Service.ImportAsync(document, Guid.NewGuid()));

        Assert.Equal("FOREIGN_PROJECT_REFERENCE", error.Code);
        Assert.Equal("links", error.Section);
        context.AssertNothingImported();
    }

    [Fact]
    public async Task A_reference_to_an_element_missing_from_the_document_is_rejected_without_writing()
    {
        var context = new TestContext();
        var document = context.Document(
            items: """{ "items": [] }""",
            links: $$"""{ "links": [ { "id": "{{Guid.NewGuid()}}", "itemId": "{{Guid.NewGuid()}}", "projectId": "{{context.Source.Id}}" } ] }""");

        var error = await Assert.ThrowsAsync<DanglingReferenceException>(() => context.Service.ImportAsync(document, Guid.NewGuid()));

        Assert.Equal("DANGLING_REFERENCE", error.Code);
        Assert.Equal(("links", "item"), (error.Section, error.Kind));
        context.AssertNothingImported();
    }

    [Fact]
    public void Validate_reports_the_same_rule_without_writing()
    {
        var context = new TestContext();
        var document = context.Document(
            items: """{ "items": [] }""",
            links: $$"""{ "links": [ { "id": "{{Guid.NewGuid()}}", "itemId": "{{Guid.NewGuid()}}", "projectId": "{{context.Source.Id}}" } ] }""");

        Assert.Throws<DanglingReferenceException>(() => context.Service.Validate(document));
        context.AssertNothingImported();
    }

    [Fact]
    public async Task A_failing_section_is_reported_to_the_caller()
    {
        var context = new TestContext();
        context.AddSourceData("Pumpa");
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);
        context.Links.FailOnImport = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.ImportAsync(snapshot, Guid.NewGuid()));
    }

    [Fact]
    public void Error_messages_do_not_contain_submitted_identifiers()
    {
        var context = new TestContext();
        var missingItem = Guid.NewGuid();
        var foreignProject = Guid.NewGuid();
        var dangling = context.Document(
            items: """{ "items": [] }""",
            links: $$"""{ "links": [ { "id": "{{Guid.NewGuid()}}", "itemId": "{{missingItem}}", "projectId": "{{context.Source.Id}}" } ] }""");
        var foreign = context.Document(
            items: $$"""{ "items": [ { "id": "{{missingItem}}", "label": "Pumpa" } ] }""",
            links: $$"""{ "links": [ { "id": "{{Guid.NewGuid()}}", "itemId": "{{missingItem}}", "projectId": "{{foreignProject}}" } ] }""");

        var danglingError = Assert.Throws<DanglingReferenceException>(() => context.Service.Validate(dangling));
        var foreignError = Assert.Throws<ForeignProjectReferenceException>(() => context.Service.Validate(foreign));

        Assert.DoesNotContain(missingItem.ToString(), danglingError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(foreignProject.ToString(), foreignError.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Two_sections_with_the_same_name_cannot_be_registered()
    {
        var store = new TestSectionStore();

        Assert.Throws<InvalidOperationException>(() => new ProjectTransferService(
            new IProjectConfigSection[] { new ItemsSection(store), new ItemsSection(store, "2.0") },
            new FixedTimeProvider(Now)));
    }

    [Fact]
    public async Task Import_into_an_empty_destination_identifier_is_rejected()
    {
        var context = new TestContext();
        var snapshot = await context.Service.CreateSnapshotAsync(context.Source);

        await Assert.ThrowsAsync<ArgumentException>(() => context.Service.ImportAsync(snapshot, Guid.Empty));
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private sealed class TestContext
    {
        public TestContext()
        {
            Store = new TestSectionStore();
            Items = new ItemsSection(Store);
            Links = new LinksSection(Store);
            Service = new ProjectTransferService(new IProjectConfigSection[] { Items, Links }, new FixedTimeProvider(Now));
            Source = ProjectExamples.Create();
        }

        public TestSectionStore Store { get; }

        public ItemsSection Items { get; }

        public LinksSection Links { get; }

        public ProjectTransferService Service { get; }

        public ScadaProject Source { get; }

        public (Guid ItemId, Guid LinkId) AddSourceData(string label)
        {
            var itemId = Guid.NewGuid();
            var linkId = Guid.NewGuid();
            Store.Items.Add(new TestItem(Source.Id, itemId, label));
            Store.Links.Add(new TestLink(Source.Id, linkId, itemId));
            return (itemId, linkId);
        }

        public ProjectExportDocument Document(string items, string links) => new(
            ProjectExportFormat.Name,
            ProjectExportFormat.CurrentSchemaVersion,
            Now,
            new ProjectExportSource(Source.Id, Source.Name, Source.ConfigVersion),
            new[]
            {
                new ProjectExportSection("items", "1.0", Json(items)),
                new ProjectExportSection("links", "1.0", Json(links))
            });

        public void AssertNothingImported()
        {
            Assert.Empty(Store.ImportOrder);
            Assert.DoesNotContain(Store.Items, item => item.ProjectId != Source.Id);
            Assert.DoesNotContain(Store.Links, link => link.ProjectId != Source.Id);
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTimeProvider(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
