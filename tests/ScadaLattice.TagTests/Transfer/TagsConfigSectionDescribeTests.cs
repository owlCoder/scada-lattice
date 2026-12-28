using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Transfer;

/// <summary>
/// Describe checks the data on its own. The registry throws on any call, so these tests also prove that nothing is read or written.
/// </summary>
public class TagsConfigSectionDescribeTests
{
    /// <summary>A valid tag key and a recognizable submitted value that must never appear in a message.</summary>
    private const string Secret = "SECRET-VALUE";

    private readonly TagsConfigSection _section = new(new ThrowingTagRegistry());

    [Fact]
    public void Describe_declares_every_tag_and_references_its_simulator_once()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var manifest = _section.Describe(Data(
            Tag(id: first.ToString("D").ToUpperInvariant()),
            Tag(id: second.ToString("D"), key: "flow")));

        Assert.Empty(manifest.Issues);
        Assert.Equal(
            new[] { new ConfigReference("tag", first.ToString("D")), new ConfigReference("tag", second.ToString("D")) },
            manifest.DeclaredIds);
        Assert.Equal(new[] { new ConfigReference("instance", TagExamples.InstanceA.ToString("D")) }, manifest.References);
        Assert.Empty(manifest.ProjectReferences);
    }

    /// <summary>No section declares CSV datasets yet, so a reference to one would reject every import.</summary>
    [Fact]
    public void Describe_does_not_reference_a_csv_source()
    {
        var manifest = _section.Describe(Data(Tag(sourceKind: "csv", sourceId: TagExamples.CsvDataset.ToString("D"))));

        Assert.Empty(manifest.Issues);
        Assert.Empty(manifest.References);
    }

    [Fact]
    public void Describe_accepts_an_empty_section_and_null_optional_fields()
    {
        var tag = Tag(key: "flow");
        tag["unit"] = null;
        tag["min"] = null;
        tag["max"] = null;

        Assert.Empty(_section.Describe(Data()).Issues);
        Assert.Empty(_section.Describe(Data(tag)).Issues);
    }

    [Fact]
    public void Describe_reads_integer_bounds_as_whole_numbers()
    {
        var counter = Tag(key: "pump.starts");
        counter["type"] = "integer";
        counter["min"] = 0;
        counter["max"] = 9_007_199_254_740_993;

        var manifest = _section.Describe(Data(counter));

        Assert.Empty(manifest.Issues);
        Assert.Single(manifest.DeclaredIds);
    }

    [Theory]
    [InlineData("root-not-object", "$", 0)]
    [InlineData("tags-missing", "$.tags", 0)]
    [InlineData("tags-not-array", "$.tags", 0)]
    [InlineData("unknown-root-property", "$.readings", 0)]
    [InlineData("tag-not-object", "$.tags[0]", 0)]
    [InlineData("telemetry-value", "$.tags[0].value", 0)]
    [InlineData("telemetry-quality", "$.tags[0].quality", 0)]
    [InlineData("repeated-property", "$.tags[0].key", 0)]
    [InlineData("missing-id", "$.tags[0].id", 0)]
    [InlineData("id-not-guid", "$.tags[0].id", 0)]
    [InlineData("id-not-d-format", "$.tags[0].id", 0)]
    [InlineData("empty-id", "$.tags[0].id", 0)]
    [InlineData("missing-source-kind", "$.tags[0].sourceKind", 0)]
    [InlineData("unknown-source-kind", "$.tags[0].sourceKind", 0)]
    [InlineData("source-id-not-guid", "$.tags[0].sourceId", 0)]
    [InlineData("source-id-not-d-format", "$.tags[0].sourceId", 0)]
    [InlineData("empty-source-id", "$.tags[0].sourceId", 0)]
    [InlineData("missing-key", "$.tags[0].key", 0)]
    [InlineData("invalid-key", "$.tags[0].key", 0)]
    [InlineData("key-not-string", "$.tags[0].key", 0)]
    [InlineData("missing-type", "$.tags[0].type", 0)]
    [InlineData("unknown-type", "$.tags[0].type", 0)]
    [InlineData("missing-access", "$.tags[0].access", 0)]
    [InlineData("unknown-access", "$.tags[0].access", 0)]
    [InlineData("unit-on-boolean", "$.tags[0].unit", 0)]
    [InlineData("unit-not-string", "$.tags[0].unit", 0)]
    [InlineData("unit-too-long", "$.tags[0].unit", 0)]
    [InlineData("min-on-boolean", "$.tags[0].min", 0)]
    [InlineData("min-not-number", "$.tags[0].min", 0)]
    [InlineData("max-not-number", "$.tags[0].max", 0)]
    [InlineData("range-reversed", "$.tags[0].max", 0)]
    [InlineData("integer-with-fraction", "$.tags[0].min", 0)]
    [InlineData("same-key-in-source", "$.tags[1].key", 1)]
    [InlineData("source-with-two-kinds", "$.tags[1].sourceKind", 1)]
    [InlineData("same-id-twice", "$.tags[1].id", 1)]
    public void Describe_reports_the_problem_at_its_path(string problem, string path, int declared)
    {
        var (data, submitted) = Broken(problem);

        var manifest = _section.Describe(data);

        Assert.Contains(manifest.Issues, issue => issue.Path == path);
        Assert.All(manifest.Issues, issue => Assert.False(string.IsNullOrWhiteSpace(issue.Message)));
        Assert.Equal(declared, manifest.DeclaredIds.Count);
        if (submitted is not null)
        {
            Assert.All(manifest.Issues, issue => Assert.DoesNotContain(submitted, issue.Message, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_tag_with_an_issue_is_not_declared_but_the_valid_ones_are()
    {
        var valid = Guid.NewGuid();
        var broken = Tag(key: "flow");
        broken["type"] = Secret;

        var manifest = _section.Describe(Data(Tag(id: valid.ToString("D")), broken));

        Assert.Equal(new ConfigReference("tag", valid.ToString("D")), Assert.Single(manifest.DeclaredIds));
        Assert.Equal("$.tags[1].type", Assert.Single(manifest.Issues).Path);
    }

    /// <summary>
    /// Broken data for one problem, and the submitted text that must not appear in any message,
    /// or null when the input holds nothing that a message could repeat.
    /// </summary>
    private static (JsonElement Data, string? Submitted) Broken(string problem)
    {
        switch (problem)
        {
            case "root-not-object":
                return (JsonSerializer.SerializeToElement(new JsonArray(Secret)), Secret);
            case "tags-missing":
                return (JsonSerializer.SerializeToElement(new JsonObject()), null);
            case "tags-not-array":
                return (JsonSerializer.SerializeToElement(new JsonObject { ["tags"] = new JsonObject() }), null);
            case "unknown-root-property":
                return (JsonSerializer.SerializeToElement(new JsonObject { ["tags"] = new JsonArray(), ["readings"] = Secret }), Secret);
            case "tag-not-object":
                return (Data(JsonValue.Create(Secret)), Secret);
            case "repeated-property":
                var json = "{\"tags\":[" + Tag().ToJsonString().TrimEnd('}') + ",\"key\":\"" + Secret + "\"}]}";
                return (JsonDocument.Parse(json).RootElement.Clone(), Secret);
            case "same-key-in-source":
                return (Data(Tag(key: Secret), Tag(key: Secret)), Secret);
            case "source-with-two-kinds":
                return (Data(Tag(), Tag(key: "flow", sourceKind: "csv")), TagExamples.InstanceA.ToString("D"));
            case "same-id-twice":
                var id = Guid.NewGuid().ToString("D");
                return (Data(Tag(id: id), Tag(id: id, key: "flow")), id);
        }

        var tag = Tag();
        string? submitted = null;
        switch (problem)
        {
            case "telemetry-value": tag["value"] = 52.5; submitted = "52.5"; break;
            case "telemetry-quality": tag["quality"] = Secret; submitted = Secret; break;
            case "missing-id": tag.Remove("id"); break;
            case "id-not-guid": tag["id"] = Secret; submitted = Secret; break;
            case "id-not-d-format": submitted = Guid.NewGuid().ToString("N"); tag["id"] = submitted; break;
            case "empty-id": submitted = Guid.Empty.ToString("D"); tag["id"] = submitted; break;
            case "missing-source-kind": tag.Remove("sourceKind"); break;
            case "unknown-source-kind": tag["sourceKind"] = Secret; submitted = Secret; break;
            case "source-id-not-guid": tag["sourceId"] = Secret; submitted = Secret; break;
            case "source-id-not-d-format": submitted = Guid.NewGuid().ToString("B"); tag["sourceId"] = submitted; break;
            case "empty-source-id": submitted = Guid.Empty.ToString("D"); tag["sourceId"] = submitted; break;
            case "missing-key": tag.Remove("key"); break;
            case "invalid-key": tag["key"] = Secret + " x"; submitted = Secret; break;
            case "key-not-string": tag["key"] = 5; break;
            case "missing-type": tag.Remove("type"); break;
            case "unknown-type": tag["type"] = Secret; submitted = Secret; break;
            case "missing-access": tag.Remove("access"); break;
            case "unknown-access": tag["access"] = Secret; submitted = Secret; break;
            case "unit-on-boolean":
                MakeBoolean(tag);
                tag["unit"] = Secret;
                submitted = Secret;
                break;
            case "unit-not-string": tag["unit"] = 5; break;
            case "unit-too-long": submitted = Secret + "-TOO-LONG-UNIT"; tag["unit"] = submitted; break;
            case "min-on-boolean":
                MakeBoolean(tag);
                tag["min"] = 0;
                break;
            case "min-not-number": tag["min"] = Secret; submitted = Secret; break;
            case "max-not-number": tag["max"] = Secret; submitted = Secret; break;
            case "range-reversed": tag["min"] = 100; tag["max"] = 0; break;
            case "integer-with-fraction": tag["type"] = "integer"; tag["min"] = 0.5; submitted = "0.5"; break;
            default: throw new ArgumentOutOfRangeException(nameof(problem), problem, "Unknown problem.");
        }

        return (Data(tag), submitted);
    }

    private static void MakeBoolean(JsonObject tag)
    {
        tag["type"] = "boolean";
        tag["access"] = "readwrite";
        tag.Remove("unit");
        tag.Remove("min");
        tag.Remove("max");
    }

    private static JsonObject Tag(
        string? id = null,
        string key = "level",
        string sourceKind = "simulator",
        string? sourceId = null) =>
        new()
        {
            ["id"] = id ?? Guid.NewGuid().ToString("D"),
            ["sourceKind"] = sourceKind,
            ["sourceId"] = sourceId ?? TagExamples.InstanceA.ToString("D"),
            ["key"] = key,
            ["type"] = "float",
            ["access"] = "read",
            ["unit"] = "%",
            ["min"] = 0,
            ["max"] = 100
        };

    private static JsonElement Data(params JsonNode?[] tags) =>
        JsonSerializer.SerializeToElement(new JsonObject { ["tags"] = new JsonArray(tags) });
}
