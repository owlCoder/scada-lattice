using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Mapping;

internal static class Columns
{
    public static ColumnMapping Timestamp(string column) => new(column, ColumnRole.Timestamp);

    public static ColumnMapping Label(string column) => new(column, ColumnRole.Label);

    public static ColumnMapping Float(string column, string tagKey, string? unit = null, double? min = null, double? max = null) =>
        new(column, ColumnRole.Value, tagKey, TagDataType.Float, unit, Bound(min), Bound(max));

    public static ColumnMapping Integer(string column, string tagKey, long? min = null, long? max = null) =>
        new(column, ColumnRole.Value, tagKey, TagDataType.Integer, null,
            min is null ? null : TagValue.Integer(min.Value),
            max is null ? null : TagValue.Integer(max.Value));

    public static ColumnMapping Boolean(string column, string tagKey) =>
        new(column, ColumnRole.Value, tagKey, TagDataType.Boolean);

    private static TagValue? Bound(double? value) => value is null ? null : TagValue.Float(value.Value);
}