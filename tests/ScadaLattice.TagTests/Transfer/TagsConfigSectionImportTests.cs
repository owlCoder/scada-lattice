using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Transfer;

public class TagsConfigSectionImportTests
{
    private static readonly Guid Destination = Guid.Parse("de5de5de-0000-4000-8000-0000000000de");

    private readonly InMemoryProjectStore _projectStore = new();
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryTagRegistry _registry;
    private readonly TagsConfigSection _section;

    public TagsConfigSectionImportTests()
    {
        _registry = new InMemoryTagRegistry(_tagStore);
        _section = new TagsConfigSection(_registry);
    }

    [Fact]
    public async Task Import_gives_tags_and_sources_new_ids_and_keeps_keys_and_attributes()
    {
        var originals = TagExamples.Tank(sourceId: TagExamples.InstanceA).Concat(TagExamples.Tank(sourceId: TagExamples.InstanceB)).ToList();
        await _registry.AddAsync(originals);
        var idMap = new IdMap();

        await _section.ImportAsync(Destination, await _section.ExportAsync(TagExamples.ProjectId), idMap);

        var imported = await _registry.ListAsync(Destination);
        Assert.Equal(originals.Count, imported.Count);
        foreach (var original in originals)
        {
            var copy = Assert.Single(imported, tag => tag.Id == idMap.Map("tag", original.Id));
            Assert.NotEqual(original.Id, copy.Id);
            Assert.Equal(Destination, copy.ProjectId);
            Assert.Equal(TagSourceKind.Simulator, copy.SourceKind);
            Assert.Equal(idMap.Map("instance", original.SourceId), copy.SourceId);
            Assert.NotEqual(original.SourceId, copy.SourceId);
            Assert.Equal(original.Key, copy.Key);
            Assert.Equal(original.DataType, copy.DataType);
            Assert.Equal(original.Access, copy.Access);
            Assert.Equal(original.Unit, copy.Unit);
            Assert.Equal(original.Range, copy.Range);
        }

        Assert.Equal(2, imported.Select(tag => tag.SourceId).Distinct().Count());
        Assert.Equal(originals.Count, (await _registry.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public async Task Telemetry_of_the_new_source_finds_the_imported_tag_by_the_same_key()
    {
        await _registry.AddAsync(TagExamples.Tank());
        var idMap = new IdMap();

        await _section.ImportAsync(Destination, await _section.ExportAsync(TagExamples.ProjectId), idMap);

        var level = await _registry.FindAsync(Destination, idMap.Map("instance", TagExamples.InstanceA), TagExamples.LevelKey);
        Assert.NotNull(level);
        Assert.Equal(TagDataType.Float, level.DataType);
    }

    [Fact]
    public async Task An_instance_section_that_maps_the_same_source_first_gets_the_same_new_id()
    {
        await _registry.AddAsync(TagExamples.Tank());
        var idMap = new IdMap();
        var instanceIdFromInstanceSection = idMap.Map("instance", TagExamples.InstanceA);

        await _section.ImportAsync(Destination, await _section.ExportAsync(TagExamples.ProjectId), idMap);

        Assert.All(await _registry.ListAsync(Destination), tag => Assert.Equal(instanceIdFromInstanceSection, tag.SourceId));
    }

    [Fact]
    public async Task A_csv_source_is_mapped_through_the_dataset_kind()
    {
        await _registry.AddAsync(TagExamples.Tank(sourceKind: TagSourceKind.Csv));
        var idMap = new IdMap();

        await _section.ImportAsync(Destination, await _section.ExportAsync(TagExamples.ProjectId), idMap);

        var imported = await _registry.ListAsync(Destination);
        Assert.Equal(3, imported.Count);
        Assert.All(imported, tag =>
        {
            Assert.Equal(TagSourceKind.Csv, tag.SourceKind);
            Assert.Equal(idMap.Map("dataset", TagExamples.CsvDataset), tag.SourceId);
        });
        Assert.NotEqual(idMap.Map("instance", TagExamples.CsvDataset), imported[0].SourceId);
    }

    [Fact]
    public async Task Integer_bounds_survive_export_and_import_exactly()
    {
        const long Max = 9_007_199_254_740_993;
        await _registry.AddAsync(new[]
        {
            TagDefinition.Create(
                Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
                "pump.starts", TagDataType.Integer, TagAccess.Read, max: TagValue.Integer(Max))
        });

        await _section.ImportAsync(Destination, await _section.ExportAsync(TagExamples.ProjectId), new IdMap());

        var imported = Assert.Single(await _registry.ListAsync(Destination));
        Assert.Equal(TagValue.Integer(Max), imported.Range!.Max);
        Assert.Null(imported.Range.Min);
    }

    [Fact]
    public async Task Import_refuses_data_that_has_issues_and_writes_nothing()
    {
        var data = JsonSerializer.SerializeToElement(new JsonObject
        {
            ["tags"] = new JsonArray(new JsonObject { ["key"] = "level" })
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => _section.ImportAsync(Destination, data, new IdMap()));

        Assert.Empty(await _registry.ListAsync(Destination));
    }

    [Fact]
    public async Task A_round_trip_through_the_export_file_keeps_every_definition()
    {
        var originals = TagExamples.Tank().Concat(TagExamples.Tank(sourceKind: TagSourceKind.Csv)).ToList();
        await _registry.AddAsync(originals);
        var transfer = new ProjectTransferService(new IProjectConfigSection[] { new InstancesStub(_registry), _section }, TimeProvider.System);

        var snapshot = await transfer.CreateSnapshotAsync(Project(TagExamples.ProjectId));
        var document = ProjectExportDocumentReader.Read(ProjectExportDocumentWriter.Write(snapshot));
        transfer.Validate(document);
        await transfer.ImportAsync(document, Destination);

        var section = Assert.Single(document.Sections, item => item.Name == "tags");
        Assert.Equal("1.0", section.Version);
        var imported = await _registry.ListAsync(Destination);
        Assert.Equal(
            originals.Select(Shape).OrderBy(shape => shape, StringComparer.Ordinal),
            imported.Select(Shape).OrderBy(shape => shape, StringComparer.Ordinal));
        Assert.Empty(imported.Select(tag => tag.Id).Intersect(originals.Select(tag => tag.Id)));
    }

    [Fact]
    public async Task Tags_without_their_simulator_instance_are_rejected_and_nothing_is_written()
    {
        await _registry.AddAsync(TagExamples.Tank());
        var transfer = new ProjectTransferService(
            new IProjectConfigSection[] { new InstancesStub(_registry), _section },
            TimeProvider.System);
        var snapshot = await transfer.CreateSnapshotAsync(Project(TagExamples.ProjectId));
        var withoutInstances = snapshot with { Sections = snapshot.Sections.Where(item => item.Name == "tags").ToList() };

        var exception = await Assert.ThrowsAsync<DanglingReferenceException>(() =>
            transfer.ImportAsync(withoutInstances, Destination));

        Assert.Equal(("tags", "instance"), (exception.Section, exception.Kind));
        Assert.Empty(await _registry.ListAsync(Destination));
    }

    [Fact]
    public async Task A_failed_import_unit_of_work_leaves_no_tags_in_the_destination()
    {
        await _registry.AddAsync(TagExamples.Tank());
        var transfer = new ProjectTransferService(
            new IProjectConfigSection[] { new InstancesStub(_registry), _section, new FailingSection() },
            TimeProvider.System);
        var unitOfWork = new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore });
        var snapshot = await transfer.CreateSnapshotAsync(Project(TagExamples.ProjectId));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            unitOfWork.ExecuteAsync(token => transfer.ImportAsync(snapshot, Destination, token)));

        Assert.Empty(await _registry.ListAsync(Destination));
        Assert.Equal(3, (await _registry.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public async Task Copying_a_project_copies_its_tags_and_leaves_the_source_unchanged()
    {
        var repository = new InMemoryProjectRepository(_projectStore);
        var source = Project(TagExamples.ProjectId);
        var destination = Project(Destination, "Kopija A");
        await repository.SaveAsync(source, ProjectConfigVersions.NotStored);
        await repository.SaveAsync(destination, ProjectConfigVersions.NotStored);
        var originals = TagExamples.Tank();
        await _registry.AddAsync(originals);
        var copy = new ProjectConfigurationCopyService(
            repository,
            new ProjectTransferService(new IProjectConfigSection[] { new InstancesStub(_registry), _section }, TimeProvider.System));

        await copy.CopyAsync(source.Id, destination.Id);

        Assert.Equal(originals.OrderBy(tag => tag.Key, StringComparer.Ordinal), await _registry.ListAsync(source.Id));
        var copied = await _registry.ListAsync(destination.Id);
        Assert.Equal(originals.Select(tag => tag.Key).Order(StringComparer.Ordinal), copied.Select(tag => tag.Key));
        Assert.Empty(copied.Select(tag => tag.Id).Intersect(originals.Select(tag => tag.Id)));
        Assert.Single(copied.Select(tag => tag.SourceId).Distinct());
        Assert.NotEqual(TagExamples.InstanceA, copied[0].SourceId);
    }

    private static ScadaProject Project(Guid id, string name = "Postrojenje A") =>
        ScadaProject.Create(id, name, "engineer-1", "engineer-1", TagExamples.ReceivedAt, ProjectConfigChangeReason.Created);

    private static string Shape(TagDefinition tag) =>
        $"{tag.SourceKind}|{tag.Key}|{tag.DataType}|{tag.Access}|{tag.Unit}|{tag.Range?.Min}|{tag.Range?.Max}";
}
