using System.Reflection;
using System.Runtime.CompilerServices;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.Historian.Persistence;

public sealed class TagReadingRecord
{
    public long Id { get; set; }
    public Guid TagId { get; set; }
    public Guid ProjectId { get; set; }
    public TagSourceKind SourceKind { get; set; }
    public Guid SourceId { get; set; }
    public TagDataType? ValueType { get; set; }
    public double? FloatValue { get; set; }
    public long? IntegerValue { get; set; }
    public bool? BooleanValue { get; set; }
    public TagQuality Quality { get; set; }
    public long Sequence { get; set; }
    public double SimulatedAtSeconds { get; set; }
    public DateTimeOffset ReceivedAt { get; set; }

    public static TagReadingRecord FromDomain(TagReading r) => new()
    {
        TagId = r.TagId,
        ProjectId = r.ProjectId,
        SourceKind = r.SourceKind,
        SourceId = r.SourceId,
        ValueType = r.Value?.DataType,
        FloatValue = r.Value?.DataType == TagDataType.Float ? r.Value.AsFloat() : null,
        IntegerValue = r.Value?.DataType == TagDataType.Integer ? r.Value.AsInteger() : null,
        BooleanValue = r.Value?.DataType == TagDataType.Boolean ? r.Value.AsBoolean() : null,
        Quality = r.Quality,
        Sequence = r.Sequence,
        SimulatedAtSeconds = r.SimulatedAt.TotalSeconds,
        ReceivedAt = r.ReceivedAt
    };

    public TagReading ToDomain()
    {
        TagValue? value = ValueType switch
        {
            TagDataType.Float when FloatValue.HasValue => TagValue.Float(FloatValue.Value),
            TagDataType.Integer when IntegerValue.HasValue => TagValue.Integer(IntegerValue.Value),
            TagDataType.Boolean when BooleanValue.HasValue => TagValue.Boolean(BooleanValue.Value),
            _ => null
        };

        var instance = (TagReading)RuntimeHelpers.GetUninitializedObject(typeof(TagReading));
        SetBackingField(instance, nameof(TagReading.TagId), TagId);
        SetBackingField(instance, nameof(TagReading.ProjectId), ProjectId);
        SetBackingField(instance, nameof(TagReading.SourceKind), SourceKind);
        SetBackingField(instance, nameof(TagReading.SourceId), SourceId);
        SetBackingField(instance, nameof(TagReading.Value), value);
        SetBackingField(instance, nameof(TagReading.Quality), Quality);
        SetBackingField(instance, nameof(TagReading.Sequence), Sequence);
        SetBackingField(instance, nameof(TagReading.SimulatedAt), TimeSpan.FromSeconds(SimulatedAtSeconds));
        SetBackingField(instance, nameof(TagReading.ReceivedAt), ReceivedAt.ToUniversalTime());
        return instance;
    }

    private static void SetBackingField<T>(TagReading target, string propertyName, T value)
    {
        var field = typeof(TagReading).GetField(
            $"<{propertyName}>k__BackingField",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(target, value);
    }
}