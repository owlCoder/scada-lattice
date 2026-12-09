using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.DatasetTests.Mapping;

public sealed class DatasetTagRegistrarTests
{
    private static readonly Guid ProjectId = new("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DatasetId = new("22222222-2222-2222-2222-222222222222");

    private static DatasetMapping Mapping() => DatasetMapping.Create(
        [
            Columns.Timestamp("timestamp"),
            Columns.Float("level", "tank.level", "%", 0, 100),
            Columns.Boolean("pump", "pump.enabled"),
            Columns.Label("attack")
        ],
        ["timestamp", "level", "pump", "attack"]).Mapping!;

    [Fact]
    public async Task Value_columns_become_csv_tags_of_the_dataset()
    {
        var registry = new InMemoryTagRegistry(new InMemoryTagStore());

        await new DatasetTagRegistrar(registry).RegisterAsync(ProjectId, DatasetId, Mapping());

        var tags = await registry.ListAsync(ProjectId, DatasetId);
        Assert.Equal(["pump.enabled", "tank.level"], tags.Select(tag => tag.Key));
        Assert.All(tags, tag => Assert.Equal(TagSourceKind.Csv, tag.SourceKind));
    }

    [Fact]
    public async Task A_failed_registration_stores_nothing()
    {
        var registry = new InMemoryTagRegistry(new InMemoryTagStore());
        await registry.AddAsync(
        [
            TagDefinition.Create(
                Guid.NewGuid(), ProjectId, TagSourceKind.Csv, DatasetId, "pump.enabled", TagDataType.Boolean, TagAccess.Read)
        ]);

        await Assert.ThrowsAsync<DuplicateTagException>(
            () => new DatasetTagRegistrar(registry).RegisterAsync(ProjectId, DatasetId, Mapping()));

        var stored = Assert.Single(await registry.ListAsync(ProjectId));
        Assert.Equal("pump.enabled", stored.Key);
    }
}