namespace ScadaLattice.Domain.Tags;

/// <summary>
/// One reading of a tag with explicit quality and both times (specification 4.1 and 7.1). Immutable.
/// Identity is copied from the tag, so a reading cannot point at a tag of another project or source.
/// A value outside the tag range is accepted only as a BAD reading; intake decides between rejecting it and
/// recording it as BAD (SC-S5), but it can never be stored as a valid value.
/// </summary>
public sealed class TagReading : IEquatable<TagReading>
{
    private TagReading(
        TagDefinition tag,
        TagValue? value,
        TagQuality quality,
        long sequence,
        TimeSpan simulatedAt,
        DateTimeOffset receivedAt)
    {
        TagId = tag.Id;
        ProjectId = tag.ProjectId;
        SourceKind = tag.SourceKind;
        SourceId = tag.SourceId;
        Value = value;
        Quality = quality;
        Sequence = sequence;
        SimulatedAt = simulatedAt;
        ReceivedAt = receivedAt;
    }

    public Guid TagId { get; }

    public Guid ProjectId { get; }

    public TagSourceKind SourceKind { get; }

    public Guid SourceId { get; }

    /// <summary>Typed value, or null only for a <see cref="TagQuality.Bad"/> reading.</summary>
    public TagValue? Value { get; }

    public TagQuality Quality { get; }

    /// <summary>Sequence number sent by the source. Ordering rules belong to the quality and sequence module.</summary>
    public long Sequence { get; }

    /// <summary>Simulation time of the reading (<c>simulatedAtSeconds</c> in telemetry). Not wall-clock time.</summary>
    public TimeSpan SimulatedAt { get; }

    /// <summary>Real UTC time at which the platform received the reading, with offset +00:00.</summary>
    public DateTimeOffset ReceivedAt { get; }

    public static TagReading Create(
        TagDefinition tag,
        TagValue? value,
        TagQuality quality,
        long sequence,
        TimeSpan simulatedAt,
        DateTimeOffset receivedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(tag);

        if (!Enum.IsDefined(quality))
        {
            throw new InvalidTagReadingException("Unknown reading quality.");
        }

        if (value is null && quality != TagQuality.Bad)
        {
            throw new InvalidTagReadingException("Only a BAD reading may have no value.");
        }

        if (value is not null && value.DataType != tag.DataType)
        {
            throw new TagValueTypeMismatchException(tag.DataType, value.DataType);
        }

        if (value is not null && quality != TagQuality.Bad && tag.Range is not null && !tag.Range.Contains(value))
        {
            throw new InvalidTagReadingException("A reading outside the tag range must be BAD.");
        }

        if (sequence < 0)
        {
            throw new InvalidTagReadingException("Reading sequence cannot be negative.");
        }

        if (simulatedAt < TimeSpan.Zero)
        {
            throw new InvalidTagReadingException("Simulation time cannot be negative.");
        }

        if (receivedAtUtc.Offset != TimeSpan.Zero)
        {
            throw new InvalidTagReadingException("Receive time must be a UTC timestamp (offset +00:00).");
        }

        return new TagReading(tag, value, quality, sequence, simulatedAt, receivedAtUtc);
    }

    public bool Equals(TagReading? other) =>
        other is not null
        && TagId == other.TagId
        && ProjectId == other.ProjectId
        && SourceKind == other.SourceKind
        && SourceId == other.SourceId
        && Equals(Value, other.Value)
        && Quality == other.Quality
        && Sequence == other.Sequence
        && SimulatedAt == other.SimulatedAt
        && ReceivedAt == other.ReceivedAt;

    public override bool Equals(object? obj) => obj is TagReading other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(TagId, Sequence, ReceivedAt);
}
