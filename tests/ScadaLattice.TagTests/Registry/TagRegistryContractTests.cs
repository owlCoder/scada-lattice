using ScadaLattice.Domain.Tags;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Registry;

public abstract class TagRegistryContractTests : TagRegistryContract
{
    private static readonly Guid ProjectId = TagExamples.ProjectId;

    [Fact]
    public async Task Added_tags_can_be_read_by_id_and_by_key()
    {
        var tank = TagExamples.Tank();

        await Registry.AddAsync(tank);

        Assert.Equal(tank[0], await SecondRegistry.GetAsync(ProjectId, tank[0].Id));
        Assert.Equal(tank[0], await SecondRegistry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
        Assert.Equal(tank[2], await SecondRegistry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.PumpEnabledKey));
    }

    [Fact]
    public async Task Unknown_tags_are_not_found()
    {
        await Registry.AddAsync(TagExamples.Tank());

        Assert.Null(await Registry.GetAsync(ProjectId, Guid.NewGuid()));
        Assert.Null(await Registry.FindAsync(ProjectId, TagExamples.InstanceA, "pressure"));
        Assert.Null(await Registry.FindAsync(ProjectId, TagExamples.InstanceB, TagExamples.LevelKey));
        Assert.Empty(await Registry.ListAsync(ProjectId, TagExamples.InstanceB));
    }

    [Fact]
    public async Task Get_rejects_an_empty_id()
    {
        var emptyProject = await Record.ExceptionAsync(() => Registry.GetAsync(Guid.Empty, Guid.NewGuid()));
        var emptyTag = await Record.ExceptionAsync(() => Registry.GetAsync(ProjectId, Guid.Empty));

        Assert.Equal("projectId", Assert.IsType<InvalidTagDefinitionException>(emptyProject).Field);
        Assert.Equal("tagId", Assert.IsType<InvalidTagDefinitionException>(emptyTag).Field);
    }

    [Fact]
    public async Task Find_list_and_remove_reject_empty_ids()
    {
        await Registry.AddAsync(TagExamples.Tank());

        await AssertEmptyIdAsync("projectId", () => Registry.FindAsync(Guid.Empty, TagExamples.InstanceA, TagExamples.LevelKey));
        await AssertEmptyIdAsync("sourceId", () => Registry.FindAsync(ProjectId, Guid.Empty, TagExamples.LevelKey));
        await AssertEmptyIdAsync("projectId", () => Registry.ListAsync(Guid.Empty));
        await AssertEmptyIdAsync("sourceId", () => Registry.ListAsync(ProjectId, Guid.Empty));
        await AssertEmptyIdAsync("projectId", () => Registry.RemoveSourceAsync(Guid.Empty, TagExamples.InstanceA));
        await AssertEmptyIdAsync("sourceId", () => Registry.RemoveSourceAsync(ProjectId, Guid.Empty));

        Assert.Equal(3, (await Registry.ListAsync(ProjectId)).Count);
    }

    [Fact]
    public async Task Adding_with_a_cancelled_token_writes_nothing()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Registry.AddAsync(TagExamples.Tank(), cancellation.Token));

        Assert.Empty(await Registry.ListAsync(ProjectId));
    }

    [Fact]
    public async Task The_same_source_id_may_have_another_kind_in_another_project()
    {
        var simulatorHere = TagExamples.Level(sourceId: TagExamples.InstanceA);
        var csvThere = TagExamples.Flow(
            projectId: TagExamples.OtherProjectId,
            sourceId: TagExamples.InstanceA,
            sourceKind: TagSourceKind.Csv);

        await Registry.AddAsync(new[] { simulatorHere });
        await Registry.AddAsync(new[] { csvThere });

        Assert.Equal(simulatorHere, await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
        Assert.Equal(csvThere, await Registry.FindAsync(TagExamples.OtherProjectId, TagExamples.InstanceA, TagExamples.FlowKey));
    }

    [Fact]
    public async Task A_tag_of_another_project_behaves_as_missing()
    {
        var level = TagExamples.Level();
        await Registry.AddAsync(new[] { level });

        Assert.Null(await Registry.GetAsync(TagExamples.OtherProjectId, level.Id));
        Assert.Null(await Registry.FindAsync(TagExamples.OtherProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
        Assert.Empty(await Registry.ListAsync(TagExamples.OtherProjectId));
    }

    [Fact]
    public async Task Find_rejects_an_invalid_key()
    {
        var exception = await Record.ExceptionAsync(() =>
            Registry.FindAsync(ProjectId, TagExamples.InstanceA, "tank level"));

        Assert.IsType<InvalidTagKeyException>(exception);
    }

    [Fact]
    public async Task Two_instances_of_the_same_model_have_separate_tags_with_the_same_keys()
    {
        var first = TagExamples.Tank(sourceId: TagExamples.InstanceA);
        var second = TagExamples.Tank(sourceId: TagExamples.InstanceB);

        await Registry.AddAsync(first.Concat(second).ToList());

        var levelA = await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey);
        var levelB = await Registry.FindAsync(ProjectId, TagExamples.InstanceB, TagExamples.LevelKey);
        Assert.Equal(first[0], levelA);
        Assert.Equal(second[0], levelB);
        Assert.NotEqual(levelA!.Id, levelB!.Id);
        Assert.Equal(
            first.Select(tag => tag.Id).Order(),
            (await Registry.ListAsync(ProjectId, TagExamples.InstanceA)).Select(tag => tag.Id).Order());
    }

    [Fact]
    public async Task A_csv_source_and_a_simulator_can_have_the_same_key_without_mixing()
    {
        var simulatorLevel = TagExamples.Level(sourceId: TagExamples.InstanceA);
        var csvLevel = TagExamples.Level(sourceId: TagExamples.CsvDataset, sourceKind: TagSourceKind.Csv);

        await Registry.AddAsync(new[] { simulatorLevel, csvLevel });

        var fromSimulator = await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey);
        var fromCsv = await Registry.FindAsync(ProjectId, TagExamples.CsvDataset, TagExamples.LevelKey);
        Assert.Equal(simulatorLevel, fromSimulator);
        Assert.Equal(TagSourceKind.Simulator, fromSimulator!.SourceKind);
        Assert.Equal(csvLevel, fromCsv);
        Assert.Equal(TagSourceKind.Csv, fromCsv!.SourceKind);
        Assert.NotEqual(fromSimulator.Id, fromCsv.Id);

        Assert.Equal(1, await Registry.RemoveSourceAsync(ProjectId, TagExamples.CsvDataset));

        Assert.Equal(simulatorLevel, await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
        Assert.Null(await Registry.FindAsync(ProjectId, TagExamples.CsvDataset, TagExamples.LevelKey));
    }

    [Fact]
    public async Task The_same_source_and_key_in_another_project_is_a_different_tag()
    {
        var here = TagExamples.Level();
        var there = TagExamples.Level(projectId: TagExamples.OtherProjectId);

        await Registry.AddAsync(new[] { here, there });

        Assert.Equal(here, await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
        Assert.Equal(there, await Registry.FindAsync(TagExamples.OtherProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
    }

    [Fact]
    public async Task Keys_that_differ_only_in_case_are_different_tags()
    {
        var lower = TagExamples.Level();
        var upper = TagDefinition.Create(
            Guid.NewGuid(), ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "Level", TagDataType.Float, TagAccess.Read);

        await Registry.AddAsync(new[] { lower, upper });

        Assert.Equal(lower, await Registry.FindAsync(ProjectId, TagExamples.InstanceA, "level"));
        Assert.Equal(upper, await Registry.FindAsync(ProjectId, TagExamples.InstanceA, "Level"));
    }

    [Fact]
    public async Task Adding_a_key_the_source_already_has_writes_nothing()
    {
        await Registry.AddAsync(new[] { TagExamples.Level() });
        var flow = TagExamples.Flow();

        var exception = await Assert.ThrowsAsync<DuplicateTagException>(() =>
            Registry.AddAsync(new[] { flow, TagExamples.Level() }));

        Assert.Equal(DuplicateTagException.ErrorCode, exception.Code);
        Assert.Equal(TagExamples.LevelKey, exception.Key);
        Assert.Equal(TagExamples.InstanceA, exception.SourceId);
        Assert.Null(await Registry.GetAsync(ProjectId, flow.Id));
        Assert.Single(await Registry.ListAsync(ProjectId));
    }

    [Fact]
    public async Task Adding_the_same_key_twice_in_one_batch_writes_nothing()
    {
        var flow = TagExamples.Flow();

        await Assert.ThrowsAsync<DuplicateTagException>(() =>
            Registry.AddAsync(new[] { flow, TagExamples.Level(), TagExamples.Level() }));

        Assert.Empty(await Registry.ListAsync(ProjectId));
    }

    [Fact]
    public async Task Adding_an_existing_tag_id_writes_nothing()
    {
        var level = TagExamples.Level();
        await Registry.AddAsync(new[] { level });
        var sameId = TagExamples.Flow(id: level.Id);

        var stored = await Assert.ThrowsAsync<DuplicateTagException>(() => Registry.AddAsync(new[] { sameId }));
        var batch = await Assert.ThrowsAsync<DuplicateTagException>(() =>
            Registry.AddAsync(new[] { TagExamples.Flow(sourceId: TagExamples.InstanceB, id: sameId.Id), sameId }));

        Assert.Equal(level.Id, stored.TagId);
        Assert.Equal(level.Id, batch.TagId);
        Assert.Equal(level, Assert.Single(await Registry.ListAsync(ProjectId)));
    }

    [Fact]
    public async Task A_source_keeps_its_kind()
    {
        await Registry.AddAsync(new[] { TagExamples.Level(sourceId: TagExamples.InstanceA) });
        var csvWithInstanceId = TagExamples.Flow(sourceId: TagExamples.InstanceA, sourceKind: TagSourceKind.Csv);

        var stored = await Assert.ThrowsAsync<TagSourceKindConflictException>(() =>
            Registry.AddAsync(new[] { csvWithInstanceId }));
        var batch = await Assert.ThrowsAsync<TagSourceKindConflictException>(() => Registry.AddAsync(new[]
        {
            TagExamples.Level(sourceId: TagExamples.InstanceB),
            TagExamples.Flow(sourceId: TagExamples.InstanceB, sourceKind: TagSourceKind.Csv)
        }));

        Assert.Equal(TagSourceKindConflictException.ErrorCode, stored.Code);
        Assert.Equal(TagSourceKind.Simulator, stored.Existing);
        Assert.Equal(TagSourceKind.Csv, stored.Requested);
        Assert.Equal(TagExamples.InstanceB, batch.SourceId);
        Assert.Single(await Registry.ListAsync(ProjectId));
    }

    [Fact]
    public async Task List_orders_by_source_then_key()
    {
        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceB).Reverse().ToList());
        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA).Reverse().ToList());

        var listed = await Registry.ListAsync(ProjectId);

        Assert.Equal(
            new[]
            {
                (TagExamples.InstanceA, "flow"), (TagExamples.InstanceA, "level"), (TagExamples.InstanceA, "pump.enabled"),
                (TagExamples.InstanceB, "flow"), (TagExamples.InstanceB, "level"), (TagExamples.InstanceB, "pump.enabled")
            },
            listed.Select(tag => (tag.SourceId, tag.Key)));
    }

    [Fact]
    public async Task List_can_be_limited_to_one_source()
    {
        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA));
        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.CsvDataset, sourceKind: TagSourceKind.Csv));

        var csvTags = await Registry.ListAsync(ProjectId, TagExamples.CsvDataset);

        Assert.Equal(3, csvTags.Count);
        Assert.All(csvTags, tag => Assert.Equal(TagSourceKind.Csv, tag.SourceKind));
    }

    [Fact]
    public async Task Removing_a_source_removes_only_its_tags_and_can_be_repeated()
    {
        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA));
        var kept = TagExamples.Tank(sourceId: TagExamples.InstanceB);
        await Registry.AddAsync(kept);

        Assert.Equal(3, await Registry.RemoveSourceAsync(ProjectId, TagExamples.InstanceA));
        Assert.Equal(0, await Registry.RemoveSourceAsync(ProjectId, TagExamples.InstanceA));
        Assert.Equal(0, await Registry.RemoveSourceAsync(TagExamples.OtherProjectId, TagExamples.InstanceB));

        Assert.Empty(await SecondRegistry.ListAsync(ProjectId, TagExamples.InstanceA));
        Assert.Equal(3, (await SecondRegistry.ListAsync(ProjectId, TagExamples.InstanceB)).Count);

        await Registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA));
        Assert.NotNull(await Registry.FindAsync(ProjectId, TagExamples.InstanceA, TagExamples.LevelKey));
    }

    private static async Task AssertEmptyIdAsync(string field, Func<Task> operation)
    {
        var exception = await Record.ExceptionAsync(operation);

        Assert.Equal(field, Assert.IsType<InvalidTagDefinitionException>(exception).Field);
    }

    [Fact]
    public async Task An_empty_batch_writes_nothing_and_a_null_entry_is_rejected()
    {
        await Registry.AddAsync(Array.Empty<TagDefinition>());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Registry.AddAsync(new[] { TagExamples.Level(), null! }));

        Assert.Empty(await Registry.ListAsync(ProjectId));
    }
}
