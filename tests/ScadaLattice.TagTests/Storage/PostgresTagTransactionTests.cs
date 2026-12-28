using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

/// <summary>What only the PostgreSQL registry has to prove: the shared transaction, concurrent writes and exact storage.</summary>
public sealed class PostgresTagTransactionTests : IClassFixture<PostgresTagDatabase>, IAsyncLifetime
{
    private readonly PostgresTagDatabase _database;
    private readonly ProjectDbContext _project;
    private readonly PostgresTagRegistry _registry;
    private readonly PostgresUnitOfWork _unitOfWork;

    public PostgresTagTransactionTests(PostgresTagDatabase database)
    {
        _database = database;
        _project = database.CreateProjectContext();
        _registry = new PostgresTagRegistry(new ProjectDbTransactionAccessor(_project));
        _unitOfWork = new PostgresUnitOfWork(_project);
    }

    public Task InitializeAsync() => _database.ClearAsync();

    public async Task DisposeAsync() => await _project.DisposeAsync();

    [Fact]
    public async Task A_failed_unit_of_work_undoes_the_project_and_its_added_and_removed_tags()
    {
        var kept = TagExamples.Level(sourceId: TagExamples.InstanceB);
        await _registry.AddAsync(new[] { kept });
        var projects = new PostgresProjectRepository(_project);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _unitOfWork.ExecuteAsync(async token =>
        {
            await projects.SaveAsync(NewProject(), ProjectConfigVersions.NotStored, token);
            await _registry.AddAsync(TagExamples.Tank(sourceId: TagExamples.InstanceA), token);
            await _registry.RemoveSourceAsync(TagExamples.ProjectId, TagExamples.InstanceB, token);
            throw new InvalidOperationException("Import failed.");
        }));

        Assert.Null(await projects.GetAsync(TagExamples.ProjectId));
        Assert.Equal(kept, Assert.Single(await _registry.ListAsync(TagExamples.ProjectId)));
    }

    [Fact]
    public async Task A_completed_unit_of_work_keeps_the_project_and_its_tags()
    {
        var projects = new PostgresProjectRepository(_project);

        await _unitOfWork.ExecuteAsync(async token =>
        {
            await projects.SaveAsync(NewProject(), ProjectConfigVersions.NotStored, token);
            await _registry.AddAsync(TagExamples.Tank(), token);
        });

        Assert.NotNull(await projects.GetAsync(TagExamples.ProjectId));
        Assert.Equal(3, (await _registry.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public async Task Tags_are_invisible_to_others_until_the_unit_of_work_completes()
    {
        await using var otherProject = _database.CreateProjectContext();
        var other = new PostgresTagRegistry(new ProjectDbTransactionAccessor(otherProject));

        await _unitOfWork.ExecuteAsync(async token =>
        {
            await _registry.AddAsync(TagExamples.Tank(), token);
            Assert.Equal(3, (await _registry.ListAsync(TagExamples.ProjectId, cancellationToken: token)).Count);
            Assert.Empty(await other.ListAsync(TagExamples.ProjectId, cancellationToken: token));
        });

        Assert.Equal(3, (await other.ListAsync(TagExamples.ProjectId)).Count);
    }

    [Fact]
    public async Task Of_two_transactions_that_add_the_same_key_the_second_gets_a_duplicate()
    {
        await using var otherProject = _database.CreateProjectContext();
        var other = new PostgresTagRegistry(new ProjectDbTransactionAccessor(otherProject));
        var first = TagExamples.Level();
        var second = Task.CompletedTask;

        await _unitOfWork.ExecuteAsync(async token =>
        {
            await _registry.AddAsync(new[] { first }, token);
            second = other.AddAsync(new[] { TagExamples.Flow(), TagExamples.Level() }, token);

            // Lets the second write pass its check and wait for this transaction. The result is the same without it.
            await Task.Delay(TimeSpan.FromMilliseconds(500), token);
        });

        var exception = await Assert.ThrowsAsync<DuplicateTagException>(() => second);
        Assert.Equal(TagExamples.LevelKey, exception.Key);
        Assert.Equal(first, Assert.Single(await _registry.ListAsync(TagExamples.ProjectId)));
    }

    [Fact]
    public async Task Every_type_of_tag_is_read_back_without_loss()
    {
        var tags = new[]
        {
            Tag("ratio", TagDataType.Float, "m³/s", TagValue.Float(-0.1), TagValue.Float(double.MaxValue)),
            Tag("count", TagDataType.Integer, "kom", TagValue.Integer(long.MinValue), TagValue.Integer(long.MaxValue)),
            Tag("lower", TagDataType.Integer, null, TagValue.Integer(0), null),
            Tag("upper", TagDataType.Float, null, null, TagValue.Float(1)),
            Tag("open", TagDataType.Boolean, null, null, null)
        };

        await _registry.AddAsync(tags);

        Assert.Equal(
            tags.OrderBy(tag => tag.Key, StringComparer.Ordinal),
            await _registry.ListAsync(TagExamples.ProjectId));
    }

    [Fact]
    public async Task Keys_are_listed_in_ordinal_order()
    {
        var keys = new[] { "b", "a_1", "a.1", "a-1", "a1", "B", "A" };
        await _registry.AddAsync(keys.Select(key => Tag(key, TagDataType.Float, null, null, null)).ToList());

        var listed = await _registry.ListAsync(TagExamples.ProjectId);

        Assert.Equal(keys.Order(StringComparer.Ordinal), listed.Select(tag => tag.Key));
    }

    private static TagDefinition Tag(string key, TagDataType dataType, string? unit, TagValue? min, TagValue? max) =>
        TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Csv, TagExamples.CsvDataset,
            key, dataType, TagAccess.ReadWrite, unit, min, max);

    private static ScadaProject NewProject() =>
        ScadaProject.Create(
            TagExamples.ProjectId, "Postrojenje A", "owner-1", "owner-1", TagExamples.ReceivedAt,
            ProjectConfigChangeReason.Created);
}
