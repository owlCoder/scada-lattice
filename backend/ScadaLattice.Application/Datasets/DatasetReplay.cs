using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Plays the rows of an imported dataset back as tag readings (SC-11). One replay plays one segment of one
/// dataset: it is <see cref="ReplayState.Ready"/> when opened, publishes the rows that have come due on every
/// <see cref="Tick"/>, keeps its position while paused, and is <see cref="ReplayState.Finished"/> once the last
/// row of the segment is out.
/// </summary>
/// <remarks>
/// A replay owns no thread and never waits: the caller decides when to tick, and the clock decides which rows are
/// due. A background service can tick it in a loop and a test can tick it with a clock it moves by hand; both see
/// the same readings, which is what makes two runs of one segment comparable.
/// <para>
/// The source file is only read. Nothing here writes to it, so a dataset can be replayed and stopped without the
/// file changing, as SC-11 requires.
/// </para>
/// </remarks>
public sealed class DatasetReplay
{
    private readonly IDatasetFileStore _files;
    private readonly IDatasetRowReader _reader;
    private readonly IDatasetReadingSink _sink;
    private readonly TimeProvider _timeProvider;
    private readonly Dataset _dataset;
    private readonly DatasetMapping _mapping;
    private readonly IReadOnlyDictionary<string, TagDefinition> _tagsByKey;

    private IReadOnlyList<DatasetRow> _rows = Array.Empty<DatasetRow>();
    private int _nextRow;
    private DateTimeOffset _startedAt;
    private DateTimeOffset _reachedDatasetTime;

    private DatasetReplay(
        Dataset dataset,
        ReplaySegment segment,
        ReplaySpeed speed,
        DatasetMapping mapping,
        IReadOnlyDictionary<string, TagDefinition> tagsByKey,
        IDatasetFileStore files,
        IDatasetRowReader reader,
        IDatasetReadingSink sink,
        TimeProvider timeProvider)
    {
        _dataset = dataset;
        Segment = segment;
        Speed = speed;
        _mapping = mapping;
        _tagsByKey = tagsByKey;
        _files = files;
        _reader = reader;
        _sink = sink;
        _timeProvider = timeProvider;
        _reachedDatasetTime = segment.From;
    }

    public ReplayState State { get; private set; } = ReplayState.Ready;

    public ReplaySegment Segment { get; }

    public ReplaySpeed Speed { get; }

    /// <summary>The number of the last row that was published, or 0 before the first one.</summary>
    public long CursorRow { get; private set; }

    /// <summary>
    /// Opens a replay of <paramref name="segment"/> of <paramref name="dataset"/>. The mapping and the tags of the
    /// dataset are read once, here, so a tick does nothing but publish readings.
    /// </summary>
    /// <exception cref="DatasetMappingException">The stored mapping no longer fits the columns of the dataset.</exception>
    /// <exception cref="InvalidOperationException">A mapped column has no tag of the dataset to be read into.</exception>
    public static async Task<DatasetReplay> OpenAsync(
        Dataset dataset,
        ReplaySegment segment,
        ReplaySpeed speed,
        IDatasetFileStore files,
        IDatasetRowReader reader,
        ITagLookup tags,
        IDatasetReadingSink sink,
        TimeProvider timeProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(speed);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(tags);
        ArgumentNullException.ThrowIfNull(sink);
        ArgumentNullException.ThrowIfNull(timeProvider);

        var mapping = DatasetMapping.Create(dataset.Mappings, dataset.Columns);
        if (mapping.Mapping is null)
        {
            throw new DatasetMappingException(mapping.Errors.ToList());
        }

        var definitions = await tags.ListAsync(dataset.ProjectId, dataset.Id, cancellationToken);
        var tagsByKey = definitions.ToDictionary(tag => tag.Key, StringComparer.Ordinal);

        foreach (var column in mapping.Mapping.ValueColumns)
        {
            if (!tagsByKey.ContainsKey(column.TagKey))
            {
                throw new InvalidOperationException("The dataset has no tag for the mapped column " + column.Column + ".");
            }
        }

        return new DatasetReplay(dataset, segment, speed, mapping.Mapping, tagsByKey, files, reader, sink, timeProvider);
    }

    /// <summary>
    /// Starts the replay at the current moment. The file is read here, so a replay started again after a reset
    /// reads its rows afresh rather than trusting what it held.
    /// </summary>
    public void Start()
    {
        State = ReplayTransitions.Next(State, ReplayCommand.Start);

        _rows = ReadSegmentRows();
        _nextRow = 0;
        CursorRow = 0;
        _startedAt = _timeProvider.GetUtcNow();
        _reachedDatasetTime = Segment.From;
    }

    /// <summary>Stops where it is. The position is kept, so a resume carries on with the next row.</summary>
    public void Pause()
    {
        // Where the replay got to is read while it is still running, and only then does the state change: read
        // afterwards, a paused replay would report the position it had at the previous tick and lose a row.
        var reached = DatasetTimeNow();

        State = ReplayTransitions.Next(State, ReplayCommand.Pause);
        _reachedDatasetTime = reached;
    }

    /// <summary>
    /// Carries on from the row the pause stopped at. The replay moves its own start so that the dataset time it
    /// had reached stays reached: a pause costs no rows and skips none.
    /// </summary>
    public void Resume()
    {
        State = ReplayTransitions.Next(State, ReplayCommand.Resume);

        long playedTicks = (_reachedDatasetTime - Segment.From).Ticks / Speed.Factor;
        _startedAt = _timeProvider.GetUtcNow().AddTicks(-playedTicks);
    }

    /// <summary>Ends the replay. What was published stays published; history is the record of what happened.</summary>
    public void Stop()
    {
        State = ReplayTransitions.Next(State, ReplayCommand.Stop);
    }

    /// <summary>Returns the replay to the beginning of its segment, ready to be started again.</summary>
    public void Reset()
    {
        State = ReplayTransitions.Next(State, ReplayCommand.Reset);

        _rows = Array.Empty<DatasetRow>();
        _nextRow = 0;
        CursorRow = 0;
        _reachedDatasetTime = Segment.From;
    }

    /// <summary>
    /// Publishes every row whose dataset time the replay has reached and returns how many rows that was. A replay
    /// that is not running publishes nothing, so a tick that arrives while it is paused is not an error.
    /// </summary>
    public int Tick()
    {
        if (State != ReplayState.Running)
        {
            return 0;
        }

        var now = _timeProvider.GetUtcNow();
        var datasetTime = ReplayClock.DatasetTimeAt(Segment, Speed, _startedAt, now);
        int published = 0;

        while (_nextRow < _rows.Count && _rows[_nextRow].Timestamp <= datasetTime)
        {
            Publish(_rows[_nextRow], now);
            CursorRow = _rows[_nextRow].RowNumber;
            _nextRow++;
            published++;
        }

        _reachedDatasetTime = datasetTime;

        if (_nextRow >= _rows.Count)
        {
            State = ReplayTransitions.Next(State, ReplayCommand.Finish);
        }

        return published;
    }

    /// <summary>The dataset time the replay has reached; the start of the segment before it is started.</summary>
    private DateTimeOffset DatasetTimeNow()
    {
        return State == ReplayState.Running
            ? ReplayClock.DatasetTimeAt(Segment, Speed, _startedAt, _timeProvider.GetUtcNow())
            : _reachedDatasetTime;
    }

    /// <summary>
    /// One reading per mapped column of the row. A cell that is missing, is not of the type of the tag or falls
    /// outside its range is published as a BAD reading rather than dropped: the quality is the record of it.
    /// A column that marks an attack is never a tag, so it is not published at all.
    /// </summary>
    private void Publish(DatasetRow row, DateTimeOffset receivedAtUtc)
    {
        var simulatedAt = ReplayClock.SimulatedAt(Segment, row.Timestamp);

        foreach (var column in _mapping.ValueColumns)
        {
            var tag = _tagsByKey[column.TagKey];
            row.Cells.TryGetValue(column.Column, out var text);
            var converted = ValueConversion.Convert(text, tag);

            _sink.Publish(TagReading.Create(
                tag,
                converted.Value,
                converted.Quality,
                row.RowNumber,
                simulatedAt,
                receivedAtUtc));
        }
    }

    /// <summary>
    /// The rows of the segment, in the order the file holds them. A row whose timestamp could not be read is no row
    /// at all; the import reported it, and a replay never sees it.
    /// </summary>
    private IReadOnlyList<DatasetRow> ReadSegmentRows()
    {
        using var content = _files.OpenRead(_dataset.Id);
        var read = _reader.Read(content, _dataset.TimestampColumn);

        return read.Rows
            .Where(row => Segment.Contains(row.Timestamp))
            .ToList();
    }
}
