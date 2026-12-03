using System.Text.Json;
using System.Text.RegularExpressions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Transfer;

/// <summary>
/// Keeps contracts/project-export/sections/tags.schema.json and its example in step with the section code.
/// </summary>
public sealed class TagsSectionContractTests
{
    private static readonly string SectionsDirectory =
        Path.Combine(FindRepositoryRoot(), "contracts", "project-export", "sections");

    [Fact]
    public async Task The_valid_example_is_described_without_issues_and_imports()
    {
        using var example = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SectionsDirectory, "examples", "tags.valid.json")));
        var registry = new InMemoryTagRegistry(new InMemoryTagStore());
        var section = new TagsConfigSection(registry);

        var manifest = section.Describe(example.RootElement);
        await section.ImportAsync(TagExamples.ProjectId, example.RootElement, new IdMap());

        Assert.Empty(manifest.Issues);
        Assert.Equal(example.RootElement.GetProperty("tags").GetArrayLength(), manifest.DeclaredIds.Count);
        Assert.Equal(manifest.DeclaredIds.Count, (await registry.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public void The_schema_matches_the_section_fields_and_tokens()
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SectionsDirectory, "tags.schema.json")));
        var root = schema.RootElement;
        var tag = root.GetProperty("$defs").GetProperty("tag");
        var properties = tag.GetProperty("properties");

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(new[] { "tags" }, Strings(root.GetProperty("required")));
        Assert.False(tag.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(
            new[] { "id", "sourceKind", "sourceId", "key", "type", "access", "unit", "min", "max" },
            properties.EnumerateObject().Select(property => property.Name));
        Assert.Equal(
            new[] { "id", "sourceKind", "sourceId", "key", "type", "access" },
            Strings(tag.GetProperty("required")));
        Assert.Equal(Enum.GetValues<TagSourceKind>().Select(TagTokens.ToToken), Strings(properties.GetProperty("sourceKind").GetProperty("enum")));
        Assert.Equal(Enum.GetValues<TagDataType>().Select(TagTokens.ToToken), Strings(properties.GetProperty("type").GetProperty("enum")));
        Assert.Equal(Enum.GetValues<TagAccess>().Select(TagTokens.ToToken), Strings(properties.GetProperty("access").GetProperty("enum")));
    }

    [Theory]
    [InlineData("level")]
    [InlineData("pump.enabled")]
    [InlineData("tank-01.level")]
    [InlineData("Level")]
    [InlineData("1level")]
    [InlineData("_level")]
    [InlineData("tank level")]
    [InlineData(" level")]
    [InlineData("nivó")]
    [InlineData("")]
    public void The_schema_key_pattern_agrees_with_the_key_rules(string key)
    {
        var pattern = KeyPattern();

        var acceptedByRules = Record.Exception(() => TagKeyRules.Require(key)) is null;

        Assert.Equal(acceptedByRules, Regex.IsMatch(key, pattern));
    }

    [Fact]
    public void The_schema_key_pattern_has_the_same_length_limit()
    {
        var pattern = KeyPattern();
        var longest = "a" + new string('b', TagKeyRules.MaxLength - 1);

        Assert.Matches(pattern, longest);
        Assert.DoesNotMatch(pattern, longest + "c");
    }

    private static string KeyPattern()
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SectionsDirectory, "tags.schema.json")));
        return schema.RootElement.GetProperty("$defs").GetProperty("tag")
            .GetProperty("properties").GetProperty("key").GetProperty("pattern").GetString()!;
    }

    private static IEnumerable<string?> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString());

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "contracts"))
                && Directory.Exists(Path.Combine(directory.FullName, "backend")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root with the contracts directory was not found.");
    }
}
