using System.Collections.Concurrent;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Keeps the replays the API has started (SC-11): at most one per dataset. The API starts, pauses, resumes, stops
/// and resets them, and a background service calls <see cref="TickAll"/> so that running replays publish their rows.
/// </summary>
/// <remarks>
/// <para>
/// Every command takes the project of the request and checks that the dataset belongs to it, so a dataset of
/// another project is reported as missing. The caller checks access to the project first.
/// </para>
/// <para>
/// Start always opens a new replay with the speed, segment and freshness limit of the request, so a stopped,
/// finished or reset replay can be played again with other settings. A replay that is running or paused must be
/// stopped first; starting it again is a conflict, as the replay states say.
/// </para>
/// <para>
/// The replays are kept in memory, like the dataset repository and the tag registry they read from. A restart of
/// the application ends them; the stored file is never changed by any of this.
/// </para>
/// </remarks>
public sealed class DatasetReplayService
{
    private readonly IDatasetRepository _datasets;
    private readonly IDatasetFileStore _files;
    private readonly IDatasetRowReader _reader;
    private readonly ITagLookup _tags;
    private readonly IDatasetReadingSink _sink;
    private readonly IDatasetReadingView _readings;
    private readonly TimeProvider _timeProvider;

    private readonly ConcurrentDictionary<Guid, DatasetReplay> _replays = new();

    // Two start requests for the same dataset must not both see "not running" and both open a replay.
    private readonly SemaphoreSlim _starting = new(1, 1);

    public DatasetReplayService(
        IDatasetRepository datasets,
        IDatasetFileStore files,
        IDatasetRowReader reader,
        ITagLookup tags,
        IDatasetReadingSink sink,
        IDatasetReadingView readings,
        TimeProvider timeProvider)
    {
        _datasets = datasets ?? throw new ArgumentNullException(nameof(datasets));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _readings = readings ?? throw new ArgumentNullException(nameof(readings));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>
    /// Opens a new replay of the dataset and starts it. A missing bound of the segment is the first or the last
    /// row of the dataset, so without either the whole dataset is played. The bounds are taken as UTC.
    /// </summary>
    /// <exception cref="DatasetNotFoundException">The dataset is not in the project.</exception>
    /// <exception cref="InvalidDatasetRequestException">The segment ends before it begins, or the limit is not positive.</exception>
    /// <exception cref="ReplayStateTransitionException">The dataset is already running or paused.</exception>
    public async Task<DatasetReplayStatus> StartAsync(
        Guid projectId,
        Guid datasetId,
        ReplaySpeed speed,
        DateTimeOffset? from,
        DateTimeOffset? to,
        TimeSpan? staleAfter,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(speed);
        if (staleAfter is not null && staleAfter.Value <= TimeSpan.Zero)
        {
            throw new InvalidDatasetRequestException("staleAfterSeconds", "The freshness limit must be longer than zero.");
        }

        var dataset = await RequireDatasetAsync(projectId, datasetId, cancellationToken).ConfigureAwait(false);
        var start = (from ?? dataset.FirstTimestamp).ToUniversalTime();
        var end = (to ?? dataset.LastTimestamp).ToUniversalTime();
        if (end < start)
        {
            throw new InvalidDatasetRequestException("to", "The segment cannot end before it begins.");
        }

        var segment = ReplaySegment.Create(start, end);

        await _starting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_replays.TryGetValue(datasetId, out var current)
                && current.State is ReplayState.Running or ReplayState.Paused)
            {
                throw new ReplayStateTransitionException(current.State, ReplayCommand.Start);
            }

            var replay = await DatasetReplay.OpenAsync(
                dataset,
                segment,
                speed,
                _files,
                _reader,
                _tags,
                _sink,
                _timeProvider,
                staleAfter,
                cancellationToken).ConfigureAwait(false);

            // Started before it is kept: a file that cannot be read leaves the previous replay where it was.
            replay.Start();
            _replays[datasetId] = replay;
        }
        finally
        {
            _starting.Release();
        }

        return await StatusAsync(dataset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pauses the running replay; its position is kept.</summary>
    public Task<DatasetReplayStatus> PauseAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default) =>
        CommandAsync(projectId, datasetId, replay => replay.Pause(), cancellationToken);

    /// <summary>Carries on from the row the pause stopped at.</summary>
    public Task<DatasetReplayStatus> ResumeAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default) =>
        CommandAsync(projectId, datasetId, replay => replay.Resume(), cancellationToken);

    /// <summary>Ends the replay. The stored file is not touched.</summary>
    public Task<DatasetReplayStatus> StopAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default) =>
        CommandAsync(projectId, datasetId, replay => replay.Stop(), cancellationToken);

    /// <summary>Returns the replay to the beginning of its segment, ready to be started again.</summary>
    public Task<DatasetReplayStatus> ResetAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default) =>
        CommandAsync(projectId, datasetId, replay => replay.Reset(), cancellationToken);

    /// <summary>Where the replay of the dataset is, and the last reading of each of its tags.</summary>
    /// <exception cref="DatasetNotFoundException">The dataset is not in the project.</exception>
    /// <exception cref="ReplayNotStartedException">The dataset has never been started.</exception>
    public async Task<DatasetReplayStatus> GetStatusAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default)
    {
        var dataset = await RequireDatasetAsync(projectId, datasetId, cancellationToken).ConfigureAwait(false);
        return await StatusAsync(dataset, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Ticks every running replay once and returns how many rows they published together. A replay that fails is
    /// left where it was and the others are still ticked; the failures are returned for the caller to log.
    /// </summary>
    public TickResult TickAll()
    {
        var published = 0;
        List<Exception>? failures = null;

        foreach (var replay in _replays.Values)
        {
            if (replay.State != ReplayState.Running)
            {
                continue;
            }

            try
            {
                published += replay.Tick();
            }
            catch (Exception exception)
            {
                (failures ??= new List<Exception>()).Add(exception);
            }
        }

        return new TickResult(published, (IReadOnlyList<Exception>?)failures ?? Array.Empty<Exception>());
    }

    private async Task<DatasetReplayStatus> CommandAsync(
        Guid projectId,
        Guid datasetId,
        Action<DatasetReplay> command,
        CancellationToken cancellationToken)
    {
        var dataset = await RequireDatasetAsync(projectId, datasetId, cancellationToken).ConfigureAwait(false);
        command(RequireReplay(datasetId));
        return await StatusAsync(dataset, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Dataset> RequireDatasetAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken)
    {
        var dataset = await _datasets.GetAsync(datasetId, cancellationToken).ConfigureAwait(false);
        if (dataset is null || dataset.ProjectId != projectId)
        {
            throw new DatasetNotFoundException(datasetId);
        }

        return dataset;
    }

    private DatasetReplay RequireReplay(Guid datasetId) =>
        _replays.TryGetValue(datasetId, out var replay) ? replay : throw new ReplayNotStartedException(datasetId);

    private async Task<DatasetReplayStatus> StatusAsync(Dataset dataset, CancellationToken cancellationToken)
    {
        var replay = RequireReplay(dataset.Id);
        var tags = await _tags.ListAsync(dataset.ProjectId, dataset.Id, cancellationToken).ConfigureAwait(false);
        var keys = tags.ToDictionary(tag => tag.Id, tag => tag.Key);

        var latest = _readings.Latest(dataset.ProjectId, dataset.Id)
            .Where(reading => keys.ContainsKey(reading.TagId))
            .Select(reading => new DatasetTagReading(keys[reading.TagId], reading))
            .OrderBy(reading => reading.TagKey, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly();

        return new DatasetReplayStatus(
            dataset.Id,
            replay.State,
            replay.Speed,
            replay.Segment,
            replay.CursorRow,
            latest);
    }
}

/// <summary>Where a replay is (SC-11).</summary>
/// <param name="DatasetId">The dataset that is replayed.</param>
/// <param name="State">The state of the replay.</param>
/// <param name="Speed">How much faster than real time it runs.</param>
/// <param name="Segment">The part of the dataset it plays.</param>
/// <param name="CursorRow">The number of the last row that was published, or 0 before the first one.</param>
/// <param name="LatestReadings">The last reading of each tag of the dataset, ordered by tag key.</param>
public sealed record DatasetReplayStatus(
    Guid DatasetId,
    ReplayState State,
    ReplaySpeed Speed,
    ReplaySegment Segment,
    long CursorRow,
    IReadOnlyList<DatasetTagReading> LatestReadings);

/// <summary>A reading of a dataset tag, with the key of the tag it belongs to.</summary>
public sealed record DatasetTagReading(string TagKey, TagReading Reading);

/// <summary>What one pass over the running replays did.</summary>
public sealed record TickResult(int PublishedRows, IReadOnlyList<Exception> Failures);