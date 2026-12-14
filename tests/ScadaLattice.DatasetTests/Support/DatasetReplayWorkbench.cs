using ScadaLattice.Application.Datasets;
using ScadaLattice.DatasetTests.Mapping;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.DatasetTests.Support;

/// <summary>
/// A project with a dataset imported into it, and replays of that dataset. Everything is in memory except the
/// dataset file, which is stored in a temporary folder exactly as the application stores it - read-only - so a
/// replay reads what a real one would read.
/// </summary>
internal sealed class DatasetReplayWorkbench : IDisposable
{
    private const string User = "engineer-1";

    public static readonly DateTimeOffset ImportedAt = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset StartedAt = new(2026, 12, 9, 13, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset FirstRow = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "scada-lattice-replay-" + Guid.NewGuid().ToString("N"));
    private readonly InMemoryProjectStore _projectStore = new();
    private readonly InMemoryProjectRepository _projects;
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryDatasetStore _datasetStore = new();
    private readonly InMemoryDatasetRepository _datasets;
    private readonly LocalDatasetFileStore _files;

    public DatasetReplayWorkbench()
    {
        _projects = new InMemoryProjectRepository(_projectStore);
        Tags = new InMemoryTagRegistry(_tagStore);
        _datasets = new InMemoryDatasetRepository(_datasetStore);
        _files = new LocalDatasetFileStore(_root);

        var createdAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(ProjectId, "Postrojenje A", "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    public Guid ProjectId { get; } = Guid.NewGuid();

    public InMemoryTagRegistry Tags { get; }

    /// <summary>The store the dataset file was imported into, for a test that wants to replay through its own.</summary>
    public IDatasetFileStore Files => _files;

    public MovableTimeProvider Clock { get; } = new(StartedAt);

    public RecordingReadingSink Sink { get; } = new();

    /// <summary>Imports one of the files from <c>TestData</c> and returns the identifier of the dataset.</summary>
    public async Task<Guid> ImportAsync(string fileName = "valid.csv", IReadOnlyList<ColumnMapping>? mappings = null)
    {
        var handler = new ImportDatasetHandler(
            _files,
            new CsvDatasetRowReader(),
            _datasets,
            new DatasetTagRegistrar(Tags),
            new ProjectLookup(_projects),
            new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore, _datasetStore }),
            new FixedTimeProvider(ImportedAt));

        var command = new ImportDatasetCommand(
            ProjectId,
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

        var result = await handler.HandleAsync(command);

        return result.DatasetId;
    }

    /// <summary>A replay of the whole dataset unless a segment is given. Nothing is started here.</summary>
    public async Task<DatasetReplay> OpenAsync(
        Guid datasetId,
        ReplaySegment? segment = null,
        ReplaySpeed? speed = null,
        TimeSpan? staleAfter = null,
        RecordingReadingSink? sink = null,
        IDatasetFileStore? files = null)
    {
        var dataset = await _datasets.GetAsync(datasetId);
        if (dataset is null)
        {
            throw new InvalidOperationException("The dataset was not imported.");
        }

        return await DatasetReplay.OpenAsync(
            dataset,
            segment ?? ReplaySegment.WholeOf(dataset),
            speed ?? ReplaySpeed.Real,
            files ?? _files,
            new CsvDatasetRowReader(),
            Tags,
            sink ?? Sink,
            Clock,
            staleAfter);
    }

    /// <summary>Imports a file and opens a replay of it in one step, for a test that needs nothing in between.</summary>
    public async Task<DatasetReplay> ImportAndOpenAsync(
        string fileName = "valid.csv",
        ReplaySegment? segment = null,
        ReplaySpeed? speed = null,
        TimeSpan? staleAfter = null)
    {
        var datasetId = await ImportAsync(fileName);

        return await OpenAsync(datasetId, segment, speed, staleAfter);
    }

    /// <summary>Reads the stored file of a dataset again and returns its SHA-256.</summary>
    public string StoredSha256(Guid datasetId) => _files.ComputeSha256(datasetId);

    public async Task<IReadOnlyList<Guid>> TagIdsAsync()
    {
        var tags = await Tags.ListAsync(ProjectId);

        return tags.Select(tag => tag.Id).ToList();
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // A stored dataset file is read-only - that is how SC-11 keeps the source unchanged - and Windows
        // refuses to delete it until the attribute is cleared.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }
}
