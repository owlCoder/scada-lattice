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
/// The tick and the commands need not come from the same thread - a background service ticks in a loop while
/// Pause, Resume, Stop and Reset arrive on API requests - so every one of them takes the same lock. A tick that
/// is under way publishes its rows to the end before a command is let in, and a command finishes before the next
/// tick begins. <see cref="State"/> and <see cref="CursorRow"/> are read without the lock: each is the snapshot of
/// the moment it was asked for, which is all a caller can be told about a replay that is running.
/// </para>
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

    private readonly TimeSpan? _staleAfter;
    private readonly Dictionary<Guid, TagTrail> _trails = new();

    // What keeps a command and a tick out of each other's way: a reset that cleared the trails while a tick was
    // walking them would throw, and the cursor and the next row would stop agreeing. See the remarks above.
    private readonly object _gate = new();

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
        TimeProvider timeProvider,
        TimeSpan? staleAfter)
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
        _staleAfter = staleAfter;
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
        TimeSpan? staleAfter = null,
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

        if (staleAfter is not null && staleAfter.Value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(staleAfter), staleAfter, "A freshness limit is longer than nothing.");
        }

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

        return new DatasetReplay(dataset, segment, speed, mapping.Mapping, tagsByKey, files, reader, sink, timeProvider, staleAfter);
    }

    /// <summary>
    /// Starts the replay at the current moment. The file is read here, so a replay started again after a reset
    /// reads its rows afresh rather than trusting what it held.
    /// </summary>
    /// <remarks>
    /// The state changes last, once the rows are in hand. A file that cannot be read - gone, locked, no longer a
    /// dataset - leaves the replay as it was, in <see cref="ReplayState.Ready"/>, and the error reaches the caller:
    /// a replay that went Running on an unread file would report the segment as played out on its first tick.
    /// </remarks>
    public void Start()
    {
        lock (_gate)
        {
            var next = ReplayTransitions.Next(State, ReplayCommand.Start);
            var rows = ReadSegmentRows();

            _rows = rows;
            _nextRow = 0;
            CursorRow = 0;
            _trails.Clear();
            _startedAt = _timeProvider.GetUtcNow();
            _reachedDatasetTime = Segment.From;
            State = next;
        }
    }

    /// <summary>Stops where it is. The position is kept, so a resume carries on with the next row.</summary>
    public void Pause()
    {
        lock (_gate)
        {
            // Where the replay got to is read while it is still running, and only then does the state change: read
            // afterwards, a paused replay would report the position it had at the previous tick and lose a row.
            var reached = DatasetTimeNow();

            State = ReplayTransitions.Next(State, ReplayCommand.Pause);
            _reachedDatasetTime = reached;
        }
    }

    /// <summary>
    /// Carries on from the row the pause stopped at. The replay moves its own start so that the dataset time it
    /// had reached stays reached: a pause costs no rows and skips none.
    /// </summary>
    public void Resume()
    {
        lock (_gate)
        {
            State = ReplayTransitions.Next(State, ReplayCommand.Resume);

            long playedTicks = (_reachedDatasetTime - Segment.From).Ticks / Speed.Factor;
            _startedAt = _timeProvider.GetUtcNow().AddTicks(-playedTicks);
        }
    }

    /// <summary>Ends the replay. What was published stays published; history is the record of what happened.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            State = ReplayTransitions.Next(State, ReplayCommand.Stop);
        }
    }

    /// <summary>Returns the replay to the beginning of its segment, ready to be started again.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            State = ReplayTransitions.Next(State, ReplayCommand.Reset);

            _rows = Array.Empty<DatasetRow>();
            _nextRow = 0;
            CursorRow = 0;
            _trails.Clear();
            _reachedDatasetTime = Segment.From;
        }
    }

    /// <summary>
    /// Publishes every row whose dataset time the replay has reached and returns how many rows that was. A replay
    /// that is not running publishes nothing, so a tick that arrives while it is paused is not an error.
    /// </summary>
    public int Tick()
    {
        lock (_gate)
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

            foreach (var trail in _trails.Values)
            {
                PublishStaleIfDue(trail.Tag, datasetTime, now);
            }

            _reachedDatasetTime = datasetTime;

            if (_nextRow >= _rows.Count)
            {
                State = ReplayTransitions.Next(State, ReplayCommand.Finish);
            }

            return published;
        }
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

        // A gap in the file is noticed before the row that ends it: in the time of the dataset the tag went stale
        // in between. Every tag that went stale is reported first and only then does the row go out, so the order
        // of the readings does not depend on how coarsely the ticks happen to fall.
        foreach (var column in _mapping.ValueColumns)
        {
            PublishStaleIfDue(_tagsByKey[column.TagKey], row.Timestamp, receivedAtUtc);
        }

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

            Remember(tag, converted, row);
        }
    }

    /// <summary>
    /// The rows of the segment, in the order the file holds them. A row whose timestamp could not be read is no row
    /// at all; the import reported it, and a replay never sees it.
    /// </summary>
    /// <remarks>
    /// The rows are streamed and only those of the segment are kept, so a replay of one minute of a long file
    /// costs one minute of rows and not the whole file. The reader refuses a row that is earlier than the one
    /// before it, so the timestamps never fall: the pass can stop at the first row past the end of the segment
    /// rather than read what no segment of this replay will ever ask for.
    /// </remarks>
    private IReadOnlyList<DatasetRow> ReadSegmentRows()
    {
        using var content = _files.OpenRead(_dataset.Id);

        var rows = new List<DatasetRow>();

        foreach (var row in _reader.ReadRows(content, _dataset.TimestampColumn))
        {
            if (row.Timestamp > Segment.To)
            {
                break;
            }

            if (Segment.Contains(row.Timestamp))
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    /// <summary>
    /// Sends the last value of a tag once as <see cref="TagQuality.Stale"/> when no row has brought a new one for
    /// longer than the freshness limit. The reading carries the value and the sequence of that last row, and the
    /// simulation time at which it went stale, so it is the same in every run of the segment.
    /// </summary>
    /// <remarks>
    /// Only a value can go stale. A tag whose last row was unusable has a BAD current reading, and nothing to
    /// repeat, so it is left alone until a row brings a value again. The limit is compared strictly, as the
    /// specification reads it: a value exactly as old as the limit is still fresh.
    /// </remarks>
    private void PublishStaleIfDue(TagDefinition tag, DateTimeOffset datasetTime, DateTimeOffset receivedAtUtc)
    {
        if (_staleAfter is null || !_trails.TryGetValue(tag.Id, out var trail) || trail.StaleSent)
        {
            return;
        }

        var staleAt = trail.RowTime + _staleAfter.Value;
        if (datasetTime <= staleAt)
        {
            return;
        }

        _sink.Publish(TagReading.Create(
            trail.Tag,
            trail.Value,
            TagQuality.Stale,
            trail.Sequence,
            ReplayClock.SimulatedAt(Segment, staleAt),
            receivedAtUtc));

        trail.StaleSent = true;
    }

    /// <summary>
    /// Keeps what the tag last carried, so a gap after it can be reported. A row without a usable value leaves the
    /// tag with nothing to repeat, and the trail goes with it.
    /// </summary>
    private void Remember(TagDefinition tag, ConvertedValue converted, DatasetRow row)
    {
        if (_staleAfter is null)
        {
            return;
        }

        if (converted.Value is null)
        {
            _trails.Remove(tag.Id);
            return;
        }

        _trails[tag.Id] = new TagTrail(tag, converted.Value, row.RowNumber, row.Timestamp);
    }

    /// <summary>What a tag last carried, and whether its gap has already been reported.</summary>
    private sealed class TagTrail(TagDefinition tag, TagValue value, long sequence, DateTimeOffset rowTime)
    {
        public TagDefinition Tag { get; } = tag;

        public TagValue Value { get; } = value;

        public long Sequence { get; } = sequence;

        public DateTimeOffset RowTime { get; } = rowTime;

        public bool StaleSent { get; set; }
    }
}
