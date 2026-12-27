using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Mapping;

public sealed class DatasetMappingTests
{
    private static readonly string[] Header = ["timestamp", "level", "flow", "attack"];

    private static ColumnMapping[] ValidColumns() =>
    [
        Columns.Timestamp("timestamp"),
        Columns.Float("level", "tank.level", "%", 0, 100),
        Columns.Float("flow", "tank.flow", "m3/s", min: 0),
        Columns.Label("attack")
    ];

    [Fact]
    public void A_complete_mapping_is_valid_without_issues()
    {
        var result = DatasetMapping.Create(ValidColumns(), Header);

        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
        var mapping = result.Mapping!;
        Assert.Equal("timestamp", mapping.TimestampColumn);
        Assert.Equal(["level", "flow"], mapping.ValueColumns.Select(column => column.Column));
        Assert.Equal(["attack"], mapping.LabelColumns);
    }

    [Fact]
    public void A_value_column_keeps_its_tag_attributes()
    {
        var level = DatasetMapping.Create(ValidColumns(), Header).Mapping!.ValueColumns[0];

        Assert.Equal("tank.level", level.TagKey);
        Assert.Equal(TagDataType.Float, level.DataType);
        Assert.Equal("%", level.Unit);
        Assert.Equal(TagValue.Float(0), level.Range!.Min);
        Assert.Equal(TagValue.Float(100), level.Range.Max);
    }

    [Fact]
    public void A_column_without_bounds_has_no_range()
    {
        var mapping = DatasetMapping.Create(
            [Columns.Timestamp("timestamp"), Columns.Boolean("level", "pump.enabled")],
            ["timestamp", "level"]).Mapping!;

        Assert.Null(mapping.ValueColumns[0].Range);
    }

    [Fact]
    public void An_unmapped_file_column_is_a_warning_and_the_mapping_stays_valid()
    {
        var result = DatasetMapping.Create(ValidColumns(), [.. Header, "P1_FCV01D"]);

        Assert.True(result.IsValid);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(MappingIssueSeverity.Warning, issue.Severity);
        Assert.Equal(MappingIssueCodes.UnmappedColumn, issue.Code);
        Assert.Equal("P1_FCV01D", issue.Column);
    }

    [Fact]
    public void A_mapped_column_missing_from_the_file_is_an_error()
    {
        var result = DatasetMapping.Create(ValidColumns(), ["timestamp", "level", "attack"]);

        Assert.False(result.IsValid);
        var issue = Assert.Single(result.Errors);
        Assert.Equal(MappingIssueCodes.MappedColumnMissing, issue.Code);
        Assert.Equal("flow", issue.Column);
        Assert.Equal("columns[2].column", issue.Field);
    }

    [Fact]
    public void The_same_tag_key_twice_is_an_error()
    {
        ColumnMapping[] columns =
        [
            Columns.Timestamp("timestamp"),
            Columns.Float("level", "tank.level"),
            Columns.Float("flow", "tank.level"),
            Columns.Label("attack")
        ];

        var result = DatasetMapping.Create(columns, Header);

        Assert.False(result.IsValid);
        var issue = Assert.Single(result.Errors);
        Assert.Equal(MappingIssueCodes.DuplicateTagKey, issue.Code);
        Assert.Equal("flow", issue.Column);
        Assert.Equal("columns[2].tagKey", issue.Field);
    }

    [Fact]
    public void Tag_keys_that_differ_only_in_case_are_different_tags()
    {
        ColumnMapping[] columns =
        [
            Columns.Timestamp("timestamp"),
            Columns.Float("level", "level"),
            Columns.Float("flow", "Level"),
            Columns.Label("attack")
        ];

        Assert.True(DatasetMapping.Create(columns, Header).IsValid);
    }

    [Fact]
    public void A_label_column_never_becomes_a_value_column()
    {
        var mapping = DatasetMapping.Create(ValidColumns(), Header).Mapping!;

        Assert.DoesNotContain(mapping.ValueColumns, column => column.Column == "attack");
    }

    [Theory]
    [InlineData("tagKey")]
    [InlineData("type")]
    [InlineData("unit")]
    [InlineData("min")]
    [InlineData("max")]
    public void A_label_column_with_tag_fields_is_an_error(string field)
    {
        var label = Columns.Label("attack");
        label = field switch
        {
            "tagKey" => label with { TagKey = "attack" },
            "type" => label with { DataType = TagDataType.Boolean },
            "unit" => label with { Unit = "x" },
            "min" => label with { Min = TagValue.Integer(0) },
            _ => label with { Max = TagValue.Integer(1) }
        };
        var columns = ValidColumns();
        columns[3] = label;

        var issue = Assert.Single(DatasetMapping.Create(columns, Header).Errors);

        Assert.Equal(MappingIssueCodes.ColumnCannotBeTag, issue.Code);
        Assert.Equal($"columns[3].{field}", issue.Field);
    }

    [Fact]
    public void A_timestamp_column_with_tag_fields_is_an_error()
    {
        var columns = ValidColumns();
        columns[0] = Columns.Timestamp("timestamp") with { TagKey = "time" };

        var issue = Assert.Single(DatasetMapping.Create(columns, Header).Errors);

        Assert.Equal(MappingIssueCodes.ColumnCannotBeTag, issue.Code);
        Assert.Equal("columns[0].tagKey", issue.Field);
    }

    [Fact]
    public void A_mapping_without_a_timestamp_column_is_an_error()
    {
        var result = DatasetMapping.Create(ValidColumns().Skip(1).ToArray(), Header);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, issue => issue.Code == MappingIssueCodes.TimestampColumnRequired);
    }

    [Fact]
    public void A_mapping_with_two_timestamp_columns_is_an_error()
    {
        var columns = ValidColumns();
        columns[3] = Columns.Timestamp("attack");

        var issue = Assert.Single(DatasetMapping.Create(columns, Header).Errors);

        Assert.Equal(MappingIssueCodes.TimestampColumnRequired, issue.Code);
    }

    [Fact]
    public void A_mapping_without_value_columns_is_an_error()
    {
        ColumnMapping[] columns = [Columns.Timestamp("timestamp"), Columns.Label("attack")];

        var issue = Assert.Single(DatasetMapping.Create(columns, ["timestamp", "attack"]).Errors);

        Assert.Equal(MappingIssueCodes.ValueColumnRequired, issue.Code);
    }

    [Fact]
    public void Mapping_the_same_column_twice_is_an_error()
    {
        var columns = ValidColumns().Append(Columns.Float("level", "tank.level2")).ToArray();

        var issue = Assert.Single(DatasetMapping.Create(columns, Header).Errors);

        Assert.Equal(MappingIssueCodes.DuplicateColumnMapping, issue.Code);
        Assert.Equal("columns[4].column", issue.Field);
    }

    [Fact]
    public void Mapping_a_column_that_appears_twice_in_the_file_is_an_error()
    {
        var issue = Assert.Single(DatasetMapping.Create(ValidColumns(), [.. Header, "level"]).Errors);

        Assert.Equal(MappingIssueCodes.AmbiguousColumn, issue.Code);
        Assert.Equal("level", issue.Column);
    }

    [Fact]
    public void Column_names_are_compared_exactly()
    {
        var result = DatasetMapping.Create(ValidColumns(), ["timestamp", "Level", "flow ", "attack"]);

        Assert.Equal(
            ["level", "flow"],
            result.Errors.Where(issue => issue.Code == MappingIssueCodes.MappedColumnMissing).Select(issue => issue.Column));
        Assert.Equal(["Level", "flow "], result.Warnings.Select(issue => issue.Column));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1level")]
    [InlineData("tank level")]
    public void An_invalid_tag_key_is_reported_with_its_field(string? key)
    {
        var columns = ValidColumns();
        columns[1] = columns[1] with { TagKey = key };

        var issue = Assert.Single(DatasetMapping.Create(columns, Header).Errors);

        Assert.Equal(MappingIssueCodes.InvalidColumnMapping, issue.Code);
        Assert.Equal("columns[1].tagKey", issue.Field);
    }

    [Fact]
    public void A_value_column_without_a_type_is_an_error()
    {
        var columns = ValidColumns();
        columns[1] = columns[1] with { DataType = null };

        Assert.Equal("columns[1].type", Assert.Single(DatasetMapping.Create(columns, Header).Errors).Field);
    }

    [Fact]
    public void Min_not_below_max_is_an_error()
    {
        var columns = ValidColumns();
        columns[1] = Columns.Float("level", "tank.level", min: 100, max: 100);

        Assert.Equal("columns[1].max", Assert.Single(DatasetMapping.Create(columns, Header).Errors).Field);
    }

    [Fact]
    public void A_bound_of_another_type_than_the_tag_is_an_error()
    {
        var columns = ValidColumns();
        columns[1] = Columns.Integer("level", "valve.steps") with { Min = TagValue.Float(0) };

        Assert.Equal("columns[1].min", Assert.Single(DatasetMapping.Create(columns, Header).Errors).Field);
    }

    [Theory]
    [InlineData("unit")]
    [InlineData("min")]
    [InlineData("max")]
    public void A_boolean_column_has_no_unit_or_range(string field)
    {
        var pump = Columns.Boolean("level", "pump.enabled");
        pump = field switch
        {
            "unit" => pump with { Unit = "x" },
            "min" => pump with { Min = TagValue.Boolean(false) },
            _ => pump with { Max = TagValue.Boolean(true) }
        };
        var columns = ValidColumns();
        columns[1] = pump;

        Assert.Equal($"columns[1].{field}", Assert.Single(DatasetMapping.Create(columns, Header).Errors).Field);
    }

    [Fact]
    public void A_unit_longer_than_the_tag_limit_is_an_error()
    {
        var columns = ValidColumns();
        columns[1] = columns[1] with { Unit = new string('m', TagDefinition.MaxUnitLength + 1) };

        Assert.Equal("columns[1].unit", Assert.Single(DatasetMapping.Create(columns, Header).Errors).Field);
    }

    [Fact]
    public void Every_problem_is_reported_at_once()
    {
        ColumnMapping[] columns =
        [
            Columns.Float("level", "tank.level"),
            Columns.Float("missing", "tank.level"),
            Columns.Label("attack") with { TagKey = "attack" }
        ];

        var result = DatasetMapping.Create(columns, Header);

        Assert.Equal(
            [
                MappingIssueCodes.MappedColumnMissing,
                MappingIssueCodes.DuplicateTagKey,
                MappingIssueCodes.ColumnCannotBeTag,
                MappingIssueCodes.TimestampColumnRequired
            ],
            result.Errors.Select(issue => issue.Code));
        Assert.Equal(["timestamp", "flow"], result.Warnings.Select(issue => issue.Column));
    }

    [Fact]
    public void Issue_messages_do_not_contain_values_from_the_file()
    {
        var columns = ValidColumns();
        columns[1] = columns[1] with { TagKey = "secret value" };

        var result = DatasetMapping.Create(columns, [.. Header, "password=hunter2"]);

        Assert.All(result.Issues, issue => Assert.DoesNotContain("secret", issue.Message));
        Assert.All(result.Issues, issue => Assert.DoesNotContain("hunter2", issue.Message));
    }

    [Theory]
    [InlineData("a-column-name-that-is-longer-than-sixty-four-characters-in-the-file")]
    [InlineData("bad\u0000name")]
    [InlineData("x\u200By")]
    [InlineData("\u202Eevil")]
    [InlineData("\u2066level")]
    [InlineData("x\U000E0041y")]
    public void A_too_long_or_invisible_column_name_is_an_error_without_the_name(string name)
    {
        var result = DatasetMapping.Create(ValidColumns(), [.. Header, name]);

        Assert.False(result.IsValid);
        var issue = Assert.Single(result.Issues);
        Assert.Equal(MappingIssueCodes.InvalidColumnName, issue.Code);
        Assert.Equal("header[4]", issue.Field);
        Assert.Null(issue.Column);
    }

    [Fact]
    public void An_empty_column_from_a_trailing_comma_is_only_unmapped()
    {
        var result = DatasetMapping.Create(ValidColumns(), [.. Header, ""]);

        Assert.True(result.IsValid);
        Assert.Equal(MappingIssueCodes.UnmappedColumn, Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void Mapping_a_column_with_a_bad_name_gives_one_error()
    {
        var name = new string('x', DatasetMapping.MaxColumnNameLength + 1);

        var result = DatasetMapping.Create([.. ValidColumns(), Columns.Float(name, "long.name")], [.. Header, name]);

        Assert.Equal(MappingIssueCodes.InvalidColumnName, Assert.Single(result.Issues).Code);
    }

    
    [Fact]
    public void A_mapped_column_with_a_bad_name_that_is_not_in_the_file_is_an_invalid_name()
    {
        var name = new string('x', DatasetMapping.MaxColumnNameLength + 1);

        var result = DatasetMapping.Create([.. ValidColumns(), Columns.Float(name, "long.name")], Header);

        var issue = Assert.Single(result.Issues);
        Assert.Equal(MappingIssueCodes.InvalidColumnName, issue.Code);
        Assert.Equal("columns[4].column", issue.Field);
        Assert.Null(issue.Column);
    }
}