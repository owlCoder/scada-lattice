using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Datasets;

/// <summary>Role of a dataset column: a process value, the timestamp, or the attack label.</summary>
public enum ColumnRole
{
    Value,
    Timestamp,
    Label
}

/// <summary>
/// Maps one dataset column to a tag (SC-11). Only a <see cref="ColumnRole.Value"/> column has a tag key,
/// a data type, a unit and a range; the timestamp and label columns never become tags, and the label is
/// never shown to the operator.
/// </summary>
public sealed record ColumnMapping(
    string Column,
    ColumnRole Role,
    string? TagKey = null,
    TagDataType? DataType = null,
    string? Unit = null,
    TagValue? Min = null,
    TagValue? Max = null);