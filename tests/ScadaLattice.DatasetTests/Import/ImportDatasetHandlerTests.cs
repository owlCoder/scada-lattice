using System.Collections.ObjectModel;
using System.Text;
using ScadaLattice.Application.Datasets;
using ScadaLattice.DatasetTests.Mapping;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.DatasetTests.Import;

public sealed class ImportDatasetHandlerTests : IDisposable
{
    private const string User = "engineer-1";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "scada-lattice-import-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly InMemoryProjectStore _projectStore = new();
    private readonly InMemoryProjectRepository _projects;
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly InMemoryDatasetStore _datasetStore = new();
    private readonly InMemoryDatasetRepository _datasets;
    private readonly LocalDatasetFileStore _files;

    public ImportDatasetHandlerTests()
    {
        _projects = new InMemoryProjectRepository(_projectStore);
        _tags = new InMemoryTagRegistry(_tagStore);
        _datasets = new InMemoryDatasetRepository(_datasetStore);
        _files = new LocalDatasetFileStore(_root);
        AddProject();
    }

    [Fact]
    public async Task ValidFile_IsImported_WithItsTagsDatasetAndFile()
    {
        var result = await Handler().HandleAsync(Command("valid.csv"));

        Assert.Equal(4, result.Report.ValidRowCount);
        Assert.Equal(0, result.Report.SkippedRowCount);
        Assert.Empty(result.Report.RowIssues);
        Assert.Empty(result.Report.MappingWarnings);
        Assert.Equal(ProjectConfigVersions.Initial + 1, result.ConfigVersion);
        Assert.Equal(ProjectConfigVersions.Initial + 1, await ConfigVersion());

        var dataset = await _datasets.GetAsync(result.DatasetId);
        Assert.NotNull(dataset);
        Assert.Equal(_projectId, dataset.ProjectId);
        Assert.Equal("valid.csv", dataset.FileName);
        Assert.Equal(4, dataset.RowCount);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero), dataset.FirstTimestamp);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 10, 0, 3, TimeSpan.Zero), dataset.LastTimestamp);
        Assert.Equal(Now, dataset.ImportedAt);
        Assert.Equal(result.Report.Sha256, dataset.Sha256);

        Assert.Equal(result.Report.Sha256, _files.ComputeSha256(result.DatasetId));
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "staging")));

        var tags = await _tags.ListAsync(_projectId, result.DatasetId);
        Assert.Equal(new[] { "tank.flow", "tank.level" }, tags.Select(tag => tag.Key));
        Assert.All(tags, tag => Assert.Equal(TagSourceKind.Csv, tag.SourceKind));
    }

    // AT-SC-09: the row with a bad timestamp is named in the report and is not part of the dataset.
    [Fact]
    public async Task InvalidTimestamp_IsReported_AndTheRowIsNotImported()
    {
        var result = await Handler().HandleAsync(Command("invalid-timestamp.csv"));

        Assert.Equal(2, result.Report.ValidRowCount);
        Assert.Equal(1, result.Report.SkippedRowCount);
        var issue = Assert.Single(result.Report.RowIssues);
        Assert.Equal(3, issue.RowNumber);
        Assert.Equal(RowIssueKind.InvalidTimestamp, issue.Kind);
        Assert.Equal(2, (await _datasets.GetAsync(result.DatasetId))!.RowCount);
    }

    [Fact]
    public async Task UnmappedColumn_GivesAWarning_AndTheImportGoesOn()
    {
        var mappings = new[] { Columns.Timestamp("timestamp"), Columns.Float("level", "tank.level"), Columns.Label("attack") };

        var result = await Handler().HandleAsync(Command("valid.csv", mappings));

        var warning = Assert.Single(result.Report.MappingWarnings);
        Assert.Equal(MappingIssueCodes.UnmappedColumn, warning.Code);
        Assert.Equal("flow", warning.Column);
    }

    [Fact]
    public async Task MappingError_StopsTheImport_AndStoresNothing()
    {
        var mappings = new[] { Columns.Timestamp("timestamp"), Columns.Float("pressure", "tank.pressure") };

        var error = await Assert.ThrowsAsync<DatasetMappingException>(
            () => Handler().HandleAsync(Command("valid.csv", mappings)));

        Assert.Contains(error.Errors, issue => issue.Code == MappingIssueCodes.MappedColumnMissing);
        await AssertNothingStored();
    }

    [Fact]
    public async Task MappingWithoutTimestampColumn_IsRejected_AndStoresNothing()
    {
        var mappings = new[] { Columns.Float("level", "tank.level") };

        var error = await Assert.ThrowsAsync<DatasetMappingException>(
            () => Handler().HandleAsync(Command("valid.csv", mappings)));

        Assert.Equal(MappingIssueCodes.TimestampColumnRequired, Assert.Single(error.Errors).Code);
        await AssertNothingStored();
    }

    [Fact]
    public async Task FileWithoutValidRows_IsRejected_AndStoresNothing()
    {
        var command = Command("valid.csv") with
        {
            Content = Text("timestamp,level,flow,attack\n2026-01-01T1O:00:00Z,50.0,0.10,0")
        };

        var error = await Assert.ThrowsAsync<DatasetEmptyException>(() => Handler().HandleAsync(command));

        Assert.Equal(RowIssueKind.InvalidTimestamp, Assert.Single(error.RowIssues).Kind);
        await AssertNothingStored();
    }

    [Fact]
    public async Task FileThatIsNotADataset_IsRejected_AndStoresNothing()
    {
        var command = Command("valid.csv") with { Content = Text("time,level\n2026-01-01T10:00:00Z,50.0") };

        await Assert.ThrowsAsync<DatasetFormatException>(() => Handler().HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task UnknownProject_IsRejected_AndStoresNothing()
    {
        var command = Command("valid.csv") with { ProjectId = Guid.NewGuid() };

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => Handler().HandleAsync(command));

        await AssertNothingStored();
    }

    [Fact]
    public async Task FailedTagRegistration_StoresNothing()
    {
        var handler = Handler(tags: new DatasetTagRegistrar(new FailingTagRegistry()));

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Command("valid.csv")));

        await AssertNothingStored();
    }

    [Fact]
    public async Task FailedDatasetSave_RollsBackTheTags_AndStoresNothing()
    {
        var handler = Handler(datasets: new FailingDatasetRepository());

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(Command("valid.csv")));

        await AssertNothingStored();
    }

    [Fact]
    public async Task FileNameWithAPath_KeepsOnlyTheName()
    {
        var command = Command("valid.csv") with { FileName = @"C:\Users\lidija\Desktop\valid.csv" };

        var result = await Handler().HandleAsync(command);

        Assert.Equal("valid.csv", (await _datasets.GetAsync(result.DatasetId))!.FileName);
    }

    [Fact]
    public async Task Report_HoldsReadOnlyCopiesOfTheIssues()
    {
        var result = await Handler().HandleAsync(Command("invalid-timestamp.csv"));

        Assert.IsType<ReadOnlyCollection<RowIssue>>(result.Report.RowIssues);
        Assert.IsType<ReadOnlyCollection<MappingIssue>>(result.Report.MappingWarnings);
    }

    [Fact]
    public async Task HaiSegment_IsImportedWithoutIssues()
    {
        var mappings = new[]
        {
            Columns.Timestamp("time"),
            Columns.Float("P1_FT01", "p1.flow"),
            Columns.Float("P1_LIT01", "p1.level"),
            Columns.Float("P1_PIT01", "p1.pressure"),
            Columns.Float("P1_TIT01", "p1.temperature"),
            Columns.Label("attack")
        };

        var result = await Handler().HandleAsync(Command("hai-segment.csv", mappings));

        Assert.Equal(300, result.Report.ValidRowCount);
        Assert.Empty(result.Report.RowIssues);
        Assert.Empty(result.Report.MappingWarnings);
        var dataset = (await _datasets.GetAsync(result.DatasetId))!;
        Assert.Equal(new DateTimeOffset(2020, 7, 7, 15, 34, 21, TimeSpan.Zero), dataset.FirstTimestamp);
        Assert.Equal(new DateTimeOffset(2020, 7, 7, 15, 39, 20, TimeSpan.Zero), dataset.LastTimestamp);
        Assert.Equal(4, (await _tags.ListAsync(_projectId, result.DatasetId)).Count);
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // Stored files are read-only; Windows refuses to delete them until the attribute is cleared.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

    private ImportDatasetHandler Handler(DatasetTagRegistrar? tags = null, IDatasetRepository? datasets = null) =>
        new(
            _files,
            new CsvDatasetRowReader(),
            datasets ?? _datasets,
            tags ?? new DatasetTagRegistrar(_tags),
            new ProjectLookup(_projects),
            new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore, _datasetStore }),
            new FixedTimeProvider(Now));

    private ImportDatasetCommand Command(string fileName, IReadOnlyList<ColumnMapping>? mappings = null) =>
        new(
            _projectId,
            fileName,
            new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", fileName))),
            mappings ?? new[]
            {
                Columns.Timestamp("timestamp"),
                Columns.Float("level", "tank.level"),
                Columns.Float("flow", "tank.flow"),
                Columns.Label("attack")
            },
            User);

    private static Stream Text(string content) => new MemoryStream(Encoding.UTF8.GetBytes(content));

    private void AddProject()
    {
        var createdAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(_projectId, "Postrojenje A", "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    private async Task<int> ConfigVersion() => (await _projects.GetAsync(_projectId))!.ConfigVersion;

    private async Task AssertNothingStored()
    {
        Assert.Empty(await _datasets.ListAsync(_projectId));
        Assert.Empty(await _tags.ListAsync(_projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await ConfigVersion());
        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    private sealed class FailingTagRegistry : ITagRegistry
    {
        public Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The tag registry is not available.");

        public Task<int> RemoveSourceAsync(Guid projectId, Guid sourceId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<TagDefinition?> FindAsync(Guid projectId, Guid sourceId, string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<TagDefinition>> ListAsync(Guid projectId, Guid? sourceId = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FailingDatasetRepository : IDatasetRepository
    {
        public Task<Dataset?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task AddAsync(Dataset dataset, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The dataset repository is not available.");

        public Task<IReadOnlyList<Dataset>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
