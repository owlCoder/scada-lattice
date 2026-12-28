using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.Infrastructure.CurrentTagValues.Postgres;

internal static class TagCurrentValueMapper
{
    public static void Write(CurrentTagValue value, TagCurrentValueRecord record)
    {
        var reading = value.Reading;
        record.TagId = reading.TagId;
        (record.ValueFloat, record.ValueInteger, record.ValueBoolean) = ToColumns(reading.Value);
        record.ReadingQuality = TagTokens.ToToken(reading.Quality);
        record.Quality = TagTokens.ToToken(value.Quality);
        record.Sequence = reading.Sequence;
        record.SimulatedAtTicks = reading.SimulatedAt.Ticks;
        record.ReceivedAt = reading.ReceivedAt;
        record.MeasuredAt = value.MeasuredAt;
        (record.ReliableValueFloat, record.ReliableValueInteger, record.ReliableValueBoolean) =
            ToColumns(value.LastReliable?.Value);
        record.ReliableMeasuredAt = value.LastReliable?.MeasuredAt;
    }

    /// <summary>
    /// Builds the value with the public operations of the model, so a stored row cannot become a value
    /// the rules do not allow.
    /// </summary>
    public static CurrentTagValue ToDomain(TagCurrentValueRecord record, TagRecord tagRecord)
    {
        var tag = TagMapper.ToDomain(tagRecord);
        var reading = ToReading(
            ToValue(record.ValueFloat, record.ValueInteger, record.ValueBoolean),
            ToQuality(record.ReadingQuality),
            record.ReceivedAt);
        var stale = ToQuality(record.Quality) == TagQuality.Stale;

        // The last reliable value was current once, so it comes back as the value before this one.
        var reliable = ToValue(record.ReliableValueFloat, record.ReliableValueInteger, record.ReliableValueBoolean);
        var previous = reliable is null
            ? null
            : CurrentTagValue.Of(ToReading(reliable, TagQuality.Good, record.ReliableMeasuredAt!.Value));
        if (record.MeasuredAt == record.ReceivedAt)
        {
            var value = CurrentTagValue.Of(reading, previous);
            return stale ? value.AsStale() : value;
        }

        // A repeated measurement keeps the time at which it was first received. The first message is not stored, and
        // only its time matters, so it has no value here.
        var first = CurrentTagValue.Of(ToReading(null, TagQuality.Bad, record.MeasuredAt), previous);
        return (stale ? first.AsStale() : first).Repeat(reading);

        TagReading ToReading(TagValue? value, TagQuality quality, DateTimeOffset receivedAt) =>
            TagReading.Create(
                tag, value, quality, record.Sequence, TimeSpan.FromTicks(record.SimulatedAtTicks), receivedAt);
    }

    private static (double? Float, long? Integer, bool? Boolean) ToColumns(TagValue? value) => value?.DataType switch
    {
        TagDataType.Float => (value.AsFloat(), null, null),
        TagDataType.Integer => (null, value.AsInteger(), null),
        TagDataType.Boolean => (null, null, value.AsBoolean()),
        _ => (null, null, null)
    };

    private static TagValue? ToValue(double? number, long? integer, bool? boolean) => (number, integer, boolean) switch
    {
        ({ } value, _, _) => TagValue.Float(value),
        (_, { } value, _) => TagValue.Integer(value),
        (_, _, { } value) => TagValue.Boolean(value),
        _ => null
    };

    private static TagQuality ToQuality(string token) =>
        TagTokens.TryParseQuality(token, out var quality)
            ? quality
            : throw new InvalidOperationException("A stored current value has an unknown quality.");
}
