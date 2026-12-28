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
        record.ValueFloat = reading.Value?.DataType == TagDataType.Float ? reading.Value.AsFloat() : null;
        record.ValueInteger = reading.Value?.DataType == TagDataType.Integer ? reading.Value.AsInteger() : null;
        record.ValueBoolean = reading.Value?.DataType == TagDataType.Boolean ? reading.Value.AsBoolean() : null;
        record.ReadingQuality = TagTokens.ToToken(reading.Quality);
        record.Quality = TagTokens.ToToken(value.Quality);
        record.Sequence = reading.Sequence;
        record.SimulatedAtTicks = reading.SimulatedAt.Ticks;
        record.ReceivedAt = reading.ReceivedAt;
        record.MeasuredAt = value.MeasuredAt;
    }

    /// <summary>
    /// Builds the value with the public operations of the model, so a stored row cannot become a value
    /// the rules do not allow.
    /// </summary>
    public static CurrentTagValue ToDomain(TagCurrentValueRecord record, TagRecord tagRecord)
    {
        var tag = TagMapper.ToDomain(tagRecord);
        var reading = ToReading(record, tag, record.ReceivedAt);

        // A repeated measurement keeps the time at which it was first received.
        var value = record.MeasuredAt == record.ReceivedAt
            ? CurrentTagValue.Of(reading)
            : CurrentTagValue.Of(ToReading(record, tag, record.MeasuredAt)).Repeat(reading);
        return ToQuality(record.Quality) == TagQuality.Stale ? value.AsStale() : value;
    }

    private static TagReading ToReading(TagCurrentValueRecord record, TagDefinition tag, DateTimeOffset receivedAt) =>
        TagReading.Create(
            tag,
            ToValue(record),
            ToQuality(record.ReadingQuality),
            record.Sequence,
            TimeSpan.FromTicks(record.SimulatedAtTicks),
            receivedAt);

    private static TagValue? ToValue(TagCurrentValueRecord record) => record switch
    {
        { ValueFloat: { } number } => TagValue.Float(number),
        { ValueInteger: { } integer } => TagValue.Integer(integer),
        { ValueBoolean: { } boolean } => TagValue.Boolean(boolean),
        _ => null
    };

    private static TagQuality ToQuality(string token) =>
        TagTokens.TryParseQuality(token, out var quality)
            ? quality
            : throw new InvalidOperationException("A stored current value has an unknown quality.");
}
