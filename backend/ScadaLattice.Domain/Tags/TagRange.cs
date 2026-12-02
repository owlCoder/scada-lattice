namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Declared value range of a numeric tag. Bounds have the type of the tag: a float tag has float bounds, and an integer
/// tag has integer bounds that are compared exactly as <see cref="long"/> values, never through <see cref="double"/>.
/// Either bound may be missing; both bounds are inclusive.
/// </summary>
public sealed class TagRange : IEquatable<TagRange>
{
    private TagRange(TagDataType dataType, TagValue? min, TagValue? max)
    {
        DataType = dataType;
        Min = min;
        Max = max;
    }

    /// <summary><see cref="TagDataType.Float"/> or <see cref="TagDataType.Integer"/>, the type of the tag and of both bounds.</summary>
    public TagDataType DataType { get; }

    public TagValue? Min { get; }

    public TagValue? Max { get; }

    /// <summary>
    /// True when the value lies within the bounds. A value of another type fails with <see cref="TagValueTypeMismatchException"/>.
    /// </summary>
    public bool Contains(TagValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.DataType != DataType)
        {
            throw new TagValueTypeMismatchException(DataType, value.DataType);
        }

        return (Min is null || Compare(value, Min) >= 0)
            && (Max is null || Compare(value, Max) <= 0);
    }

    public bool Equals(TagRange? other) =>
        other is not null && DataType == other.DataType && Equals(Min, other.Min) && Equals(Max, other.Max);

    public override bool Equals(object? obj) => obj is TagRange other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(DataType, Min, Max);

    /// <summary>Returns null when neither bound is given.</summary>
    internal static TagRange? Create(TagDataType dataType, TagValue? min, TagValue? max)
    {
        if (min is null && max is null)
        {
            return null;
        }

        if (dataType == TagDataType.Boolean)
        {
            throw new InvalidTagDefinitionException(min is not null ? "min" : "max", "A boolean tag has no range.");
        }

        RequireBound(dataType, min, "min");
        RequireBound(dataType, max, "max");

        if (min is not null && max is not null && Compare(min, max) >= 0)
        {
            throw new InvalidTagDefinitionException("max", "Tag range maximum must be greater than the minimum.");
        }

        return new TagRange(dataType, min, max);
    }

    private static void RequireBound(TagDataType dataType, TagValue? bound, string field)
    {
        if (bound is not null && bound.DataType != dataType)
        {
            throw new InvalidTagDefinitionException(field, "A range bound must have the type of the tag.");
        }
    }

    private static int Compare(TagValue left, TagValue right) =>
        left.DataType == TagDataType.Integer
            ? left.AsInteger().CompareTo(right.AsInteger())
            : left.AsFloat().CompareTo(right.AsFloat());
}
