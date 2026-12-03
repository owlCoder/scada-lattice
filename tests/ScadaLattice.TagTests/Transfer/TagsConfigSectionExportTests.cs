using System.Text.Json;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Transfer;

public class TagsConfigSectionExportTests
{
    private static readonly string[] AllFields =
        { "id", "sourceKind", "sourceId", "key", "type", "access", "unit", "min", "max" };

    private readonly InMemoryTagRegistry _registry = new(new InMemoryTagStore());

    [Fact]
    public void The_section_is_named_tags_with_version_1_0()
    {
        var section = new TagsConfigSection(_registry);

        Assert.Equal("tags", section.Name);
        Assert.Equal("1.0", section.Version);
    }

    [Fact]
    public async Task Export_writes_every_definition_field_of_the_project_tags()
    {
        var level = TagExamples.Level();
        var pump = TagExamples.PumpEnabled();
        await _registry.AddAsync(new[] { pump, level });
        await _registry.AddAsync(new[] { TagExamples.Level(projectId: TagExamples.OtherProjectId) });

        var data = await new TagsConfigSection(_registry).ExportAsync(TagExamples.ProjectId);

        Assert.Equal(new[] { "tags" }, data.EnumerateObject().Select(property => property.Name));
        var tags = data.GetProperty("tags").EnumerateArray().ToList();
        Assert.Equal(2, tags.Count);

        var first = tags[0];
        Assert.Equal(AllFields, first.EnumerateObject().Select(property => property.Name));
        Assert.Equal(level.Id.ToString("D"), first.GetProperty("id").GetString());
        Assert.Equal("simulator", first.GetProperty("sourceKind").GetString());
        Assert.Equal(TagExamples.InstanceA.ToString("D"), first.GetProperty("sourceId").GetString());
        Assert.Equal("level", first.GetProperty("key").GetString());
        Assert.Equal("float", first.GetProperty("type").GetString());
        Assert.Equal("read", first.GetProperty("access").GetString());
        Assert.Equal("%", first.GetProperty("unit").GetString());
        Assert.Equal(0, first.GetProperty("min").GetDouble());
        Assert.Equal(100, first.GetProperty("max").GetDouble());

        var second = tags[1];
        Assert.Equal(AllFields.Take(6), second.EnumerateObject().Select(property => property.Name));
        Assert.Equal(pump.Id.ToString("D"), second.GetProperty("id").GetString());
        Assert.Equal("pump.enabled", second.GetProperty("key").GetString());
        Assert.Equal("boolean", second.GetProperty("type").GetString());
        Assert.Equal("readwrite", second.GetProperty("access").GetString());
    }

    [Fact]
    public async Task Export_orders_tags_by_source_then_key_so_the_section_content_is_repeatable()
    {
        await _registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceB).Reverse().ToList());
        await _registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA).Reverse().ToList());
        var section = new TagsConfigSection(_registry);

        var first = await section.ExportAsync(TagExamples.ProjectId);
        var second = await section.ExportAsync(TagExamples.ProjectId);

        Assert.Equal(first.GetRawText(), second.GetRawText());
        Assert.Equal(
            new[] { "flow", "level", "pump.enabled", "flow", "level", "pump.enabled" },
            first.GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("key").GetString()));
        Assert.Equal(
            TagExamples.InstanceA.ToString("D"),
            first.GetProperty("tags")[0].GetProperty("sourceId").GetString());
    }

    [Fact]
    public async Task Export_keeps_the_kind_of_a_csv_source()
    {
        await _registry.AddAsync(new[] { TagExamples.Flow(sourceKind: TagSourceKind.Csv) });

        var data = await new TagsConfigSection(_registry).ExportAsync(TagExamples.ProjectId);

        var tag = Assert.Single(data.GetProperty("tags").EnumerateArray());
        Assert.Equal("csv", tag.GetProperty("sourceKind").GetString());
        Assert.Equal(TagExamples.CsvDataset.ToString("D"), tag.GetProperty("sourceId").GetString());
    }

    [Fact]
    public async Task Export_writes_integer_bounds_as_exact_whole_numbers()
    {
        await _registry.AddAsync(new[]
        {
            TagDefinition.Create(
                Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
                "pump.starts", TagDataType.Integer, TagAccess.Read,
                min: TagValue.Integer(-1), max: TagValue.Integer(9_007_199_254_740_993))
        });

        var data = await new TagsConfigSection(_registry).ExportAsync(TagExamples.ProjectId);

        var tag = Assert.Single(data.GetProperty("tags").EnumerateArray());
        Assert.Equal("-1", tag.GetProperty("min").GetRawText());
        Assert.Equal("9007199254740993", tag.GetProperty("max").GetRawText());
    }

    [Fact]
    public async Task Export_of_a_project_without_tags_is_an_empty_list()
    {
        var data = await new TagsConfigSection(_registry).ExportAsync(TagExamples.ProjectId);

        Assert.Equal(JsonValueKind.Array, data.GetProperty("tags").ValueKind);
        Assert.Equal(0, data.GetProperty("tags").GetArrayLength());
    }

    [Fact]
    public async Task Exported_data_is_described_without_issues()
    {
        var tank = TagExamples.Tank();
        await _registry.AddAsync(tank);
        var section = new TagsConfigSection(_registry);

        var manifest = section.Describe(await section.ExportAsync(TagExamples.ProjectId));

        Assert.Empty(manifest.Issues);
        Assert.Equal(
            tank.Select(tag => tag.Id.ToString("D")).Order(),
            manifest.DeclaredIds.Select(reference => reference.Id).Order());
    }
}
