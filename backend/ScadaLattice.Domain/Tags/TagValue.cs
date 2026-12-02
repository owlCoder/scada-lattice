using System.Globalization;

namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Typed value of a reading. A float is always finite. There is no implicit conversion between types.
/// </summary>
public sealed class TagValue : IEquatable<TagValue>
{
    private readonly double _float;
    private readonly long _integer;
    private readonly bool _boolean;

    private TagValue(TagDataType dataType, double floatValue, long integerValue, bool booleanValue)
    {
        DataType = dataType;
        _float = floatValue;
        _integer = integerValue;
        _boolean = booleanValue;
    }

    public TagDataType DataType { get; }

    public static TagValue Float(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new InvalidTagValueException("A float tag value must be a finite number.");
        }

        return new TagValue(TagDataType.Float, value, 0, false);
    }

    public static TagValue Integer(long value) => new(TagDataType.Integer, 0, value, false);

    public static TagValue Boolean(bool value) => new(TagDataType.Boolean, 0, 0, value);

    public double AsFloat() =>
        DataType == TagDataType.Float ? _float : throw new TagValueTypeMismatchException(TagDataType.Float, DataType);

    public long AsInteger() =>
        DataType == TagDataType.Integer ? _integer : throw new TagValueTypeMismatchException(TagDataType.Integer, DataType);

    public bool AsBoolean() =>
        DataType == TagDataType.Boolean ? _boolean : throw new TagValueTypeMismatchException(TagDataType.Boolean, DataType);

    public bool Equals(TagValue? other) =>
        other is not null
        && DataType == other.DataType
        && DataType switch
        {
            TagDataType.Float => _float.Equals(other._float),
            TagDataType.Integer => _integer == other._integer,
            _ => _boolean == other._boolean
        };

    public override bool Equals(object? obj) => obj is TagValue other && Equals(other);

    public override int GetHashCode() => DataType switch
    {
        TagDataType.Float => HashCode.Combine(DataType, _float),
        TagDataType.Integer => HashCode.Combine(DataType, _integer),
        _ => HashCode.Combine(DataType, _boolean)
    };

    /// <summary>Culture-independent text, for example <c>52.5</c>, <c>3</c> or <c>true</c>.</summary>
    public override string ToString() => DataType switch
    {
        TagDataType.Float => _float.ToString("R", CultureInfo.InvariantCulture),
        TagDataType.Integer => _integer.ToString(CultureInfo.InvariantCulture),
        _ => _boolean ? "true" : "false"
    };
}
