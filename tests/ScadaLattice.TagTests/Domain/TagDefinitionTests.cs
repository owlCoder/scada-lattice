using ScadaLattice.Domain.Tags;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Domain;

public class TagDefinitionTests
{
    [Fact]
    public void Create_keeps_every_attribute_of_the_level_tag()
    {
        var id = Guid.NewGuid();

        var tag = TagDefinition.Create(
            id,
            TagExamples.ProjectId,
            TagSourceKind.Simulator,
            TagExamples.InstanceA,
            "level",
            TagDataType.Float,
            TagAccess.Read,
            unit: " % ",
            min: TagValue.Float(0),
            max: TagValue.Float(100));

        Assert.Equal(id, tag.Id);
        Assert.Equal(TagExamples.ProjectId, tag.ProjectId);
        Assert.Equal(TagSourceKind.Simulator, tag.SourceKind);
        Assert.Equal(TagExamples.InstanceA, tag.SourceId);
        Assert.Equal("level", tag.Key);
        Assert.Equal(TagDataType.Float, tag.DataType);
        Assert.Equal(TagAccess.Read, tag.Access);
        Assert.Equal("%", tag.Unit);
        Assert.NotNull(tag.Range);
        Assert.Equal(TagDataType.Float, tag.Range.DataType);
        Assert.Equal(TagValue.Float(0), tag.Range.Min);
        Assert.Equal(TagValue.Float(100), tag.Range.Max);
    }

    [Fact]
    public void Create_accepts_a_csv_dataset_as_the_source()
    {
        var tag = TagExamples.Level(sourceKind: TagSourceKind.Csv);

        Assert.Equal(TagSourceKind.Csv, tag.SourceKind);
        Assert.Equal(TagExamples.CsvDataset, tag.SourceId);
    }

    [Fact]
    public void Create_without_unit_or_range_leaves_them_empty()
    {
        var tag = TagExamples.PumpEnabled();

        Assert.Equal(TagDataType.Boolean, tag.DataType);
        Assert.Equal(TagAccess.ReadWrite, tag.Access);
        Assert.Null(tag.Unit);
        Assert.Null(tag.Range);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_treats_a_blank_unit_as_none(string unit)
    {
        var tag = TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "level", TagDataType.Float, TagAccess.Read, unit: unit);

        Assert.Null(tag.Unit);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("projectId")]
    [InlineData("sourceId")]
    public void Create_rejects_an_empty_identifier(string field)
    {
        var exception = Assert.Throws<InvalidTagDefinitionException>(() => TagDefinition.Create(
            field == "id" ? Guid.Empty : Guid.NewGuid(),
            field == "projectId" ? Guid.Empty : TagExamples.ProjectId,
            TagSourceKind.Simulator,
            field == "sourceId" ? Guid.Empty : TagExamples.InstanceA,
            "level",
            TagDataType.Float,
            TagAccess.Read));

        Assert.Equal(field, exception.Field);
        Assert.Equal(InvalidTagDefinitionException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Create_rejects_an_invalid_key()
    {
        Assert.Throws<InvalidTagKeyException>(() => TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "tank level", TagDataType.Float, TagAccess.Read));
    }

    [Fact]
    public void Create_rejects_unknown_enum_values()
    {
        Assert.Equal("sourceKind", CreateInvalid(sourceKind: (TagSourceKind)99).Field);
        Assert.Equal("dataType", CreateInvalid(dataType: (TagDataType)99).Field);
        Assert.Equal("access", CreateInvalid(access: (TagAccess)99).Field);
    }

    [Fact]
    public void Create_rejects_a_unit_or_range_on_a_boolean_tag()
    {
        Assert.Equal("unit", CreateInvalid(dataType: TagDataType.Boolean, unit: "on").Field);
        Assert.Equal("min", CreateInvalid(dataType: TagDataType.Boolean, min: TagValue.Float(0)).Field);
        Assert.Equal("max", CreateInvalid(dataType: TagDataType.Boolean, max: TagValue.Float(1)).Field);
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(100, 0)]
    public void Create_requires_the_maximum_above_the_minimum(double min, double max)
    {
        Assert.Equal("max", CreateInvalid(min: TagValue.Float(min), max: TagValue.Float(max)).Field);
        Assert.Equal(
            "max",
            CreateInvalid(dataType: TagDataType.Integer, min: TagValue.Integer((long)min), max: TagValue.Integer((long)max)).Field);
    }

    [Fact]
    public void Create_requires_bounds_of_the_tag_type()
    {
        Assert.Equal("min", CreateInvalid(dataType: TagDataType.Float, min: TagValue.Integer(0)).Field);
        Assert.Equal("max", CreateInvalid(dataType: TagDataType.Integer, max: TagValue.Float(10)).Field);
        Assert.Equal("min", CreateInvalid(dataType: TagDataType.Integer, min: TagValue.Boolean(false)).Field);
    }

    [Fact]
    public void Integer_bounds_are_compared_exactly_as_whole_numbers()
    {
        // 2^53: above it a double cannot tell neighbouring whole numbers apart.
        const long Limit = 9_007_199_254_740_992;
        var counter = TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "pump.starts", TagDataType.Integer, TagAccess.Read, min: TagValue.Integer(0), max: TagValue.Integer(Limit));

        Assert.Equal(TagValue.Integer(Limit), counter.Range!.Max);
        Assert.True(counter.Range.Contains(TagValue.Integer(Limit)));
        Assert.False(counter.Range.Contains(TagValue.Integer(Limit + 1)));

        var narrow = TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "pump.starts", TagDataType.Integer, TagAccess.Read, min: TagValue.Integer(Limit), max: TagValue.Integer(Limit + 1));
        Assert.Equal(TagValue.Integer(Limit + 1), narrow.Range!.Max);
    }

    [Fact]
    public void Create_accepts_a_single_bound()
    {
        var flow = TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "flow", TagDataType.Float, TagAccess.Read, unit: "m3/s", min: TagValue.Float(0));

        Assert.Null(flow.Range!.Max);
        Assert.True(flow.Range.Contains(TagValue.Float(1e9)));
        Assert.False(flow.Range.Contains(TagValue.Float(-0.01)));
    }

    [Fact]
    public void Create_limits_the_unit_to_sixteen_characters_without_control_characters()
    {
        Assert.Equal("m³/s", TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "flow", TagDataType.Float, TagAccess.Read, unit: "m³/s").Unit);
        Assert.Equal(
            new string('u', TagDefinition.MaxUnitLength),
            TagDefinition.Create(
                Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
                "flow", TagDataType.Float, TagAccess.Read, unit: new string('u', TagDefinition.MaxUnitLength)).Unit);

        Assert.Equal("unit", CreateInvalid(unit: new string('u', TagDefinition.MaxUnitLength + 1)).Field);
        Assert.Equal("unit", CreateInvalid(unit: "m\u0001").Field);
    }

    [Fact]
    public void Range_includes_both_bounds()
    {
        var range = TagExamples.Level().Range!;

        Assert.True(range.Contains(TagValue.Float(0)));
        Assert.True(range.Contains(TagValue.Float(100)));
        Assert.False(range.Contains(TagValue.Float(-0.1)));
        Assert.False(range.Contains(TagValue.Float(100.1)));
    }

    [Fact]
    public void Range_rejects_a_value_of_another_type()
    {
        var exception = Assert.Throws<TagValueTypeMismatchException>(() =>
            TagExamples.Level().Range!.Contains(TagValue.Integer(50)));

        Assert.Equal(TagDataType.Float, exception.Expected);
        Assert.Equal(TagDataType.Integer, exception.Actual);
    }

    [Fact]
    public void Definitions_with_the_same_attributes_are_equal()
    {
        var id = Guid.NewGuid();

        var first = TagExamples.Level(id: id);
        var second = TagExamples.Level(id: id);

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.NotEqual(first, TagExamples.Level(id: id, sourceId: TagExamples.InstanceB));
    }

    private static InvalidTagDefinitionException CreateInvalid(
        TagSourceKind sourceKind = TagSourceKind.Simulator,
        TagDataType dataType = TagDataType.Float,
        TagAccess access = TagAccess.Read,
        string? unit = null,
        TagValue? min = null,
        TagValue? max = null) =>
        Assert.Throws<InvalidTagDefinitionException>(() => TagDefinition.Create(
            Guid.NewGuid(),
            TagExamples.ProjectId,
            sourceKind,
            TagExamples.InstanceA,
            "level",
            dataType,
            access,
            unit,
            min,
            max));
}
