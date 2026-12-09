using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Mapping;

public sealed class ValueConversionTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DatasetId = new("22222222-2222-2222-2222-222222222222");

    private static TagDefinition Tag(TagDataType type, TagValue? min = null, TagValue? max = null) => TagDefinition.Create(
        Guid.NewGuid(), ProjectId, TagSourceKind.Csv, DatasetId, "tag", type, TagAccess.Read, min: min, max: max);

    private static TagDefinition Level() => Tag(TagDataType.Float, TagValue.Float(0), TagValue.Float(100));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_cell_is_bad_without_a_value(string? text)
    {
        var result = ValueConversion.Convert(text, Level());

        Assert.Equal(TagQuality.Bad, result.Quality);
        Assert.Null(result.Value);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("52,5")]
    public void Text_that_is_not_a_number_is_bad(string text)
    {
        var result = ValueConversion.Convert(text, Level());

        Assert.Equal(TagQuality.Bad, result.Quality);
        Assert.Null(result.Value);
    }

    [Fact]
    public void A_value_outside_the_range_is_bad()
    {
        Assert.Equal(TagQuality.Bad, ValueConversion.Convert("150", Level()).Quality);
    }

    [Fact]
    public void A_value_in_the_range_is_good()
    {
        var result = ValueConversion.Convert("52.5", Level());

        Assert.Equal(TagQuality.Good, result.Quality);
        Assert.Equal(TagValue.Float(52.5), result.Value);
    }

    [Fact]
    public void Integer_and_boolean_cells_are_converted_to_their_type()
    {
        Assert.Equal(TagValue.Integer(42), ValueConversion.Convert("42", Tag(TagDataType.Integer)).Value);
        Assert.Equal(TagValue.Boolean(true), ValueConversion.Convert("1", Tag(TagDataType.Boolean)).Value);
        Assert.Equal(TagValue.Boolean(false), ValueConversion.Convert("0", Tag(TagDataType.Boolean)).Value);
    }
}