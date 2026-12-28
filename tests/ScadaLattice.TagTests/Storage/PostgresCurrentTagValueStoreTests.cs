using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues.Postgres;
using ScadaLattice.TagTests.Quality;

namespace ScadaLattice.TagTests.Storage;

/// <summary>The same contract as the in-memory store (ARH-05), over PostgreSQL.</summary>
public sealed class PostgresCurrentTagValueStoreTests
    : CurrentTagValueStoreContractTests, IClassFixture<PostgresTagDatabase>, IAsyncLifetime
{
    private readonly PostgresTagDatabase _database;

    public PostgresCurrentTagValueStoreTests(PostgresTagDatabase database)
    {
        _database = database;
        Store = new StoreWithRegisteredTags(database);
    }

    protected override ICurrentTagValueStore Store { get; }

    public Task InitializeAsync() => _database.ClearAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    /// <summary>
    /// The contract tests apply readings of tags they never register, which the foreign key does not allow.
    /// This adds the missing tag row first; every operation itself is the real store.
    /// </summary>
    private sealed class StoreWithRegisteredTags(PostgresTagDatabase database) : ICurrentTagValueStore
    {
        private readonly PostgresCurrentTagValueStore _store = new(database);

        public Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
            _store.GetAsync(projectId, tagId, cancellationToken);

        public Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default) =>
            _store.ListAsync(cancellationToken);

        public async Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default)
        {
            var key = $"t{reading.TagId:N}";
            var kind = TagTokens.ToToken(reading.SourceKind);
            await using (var context = database.CreateDbContext())
            {
                await context.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO tags (id, project_id, source_kind, source_id, key, data_type, access)
                    VALUES ({reading.TagId}, {reading.ProjectId}, {kind}, {reading.SourceId}, {key}, 'float', 'read')
                    ON CONFLICT DO NOTHING
                    """,
                    cancellationToken);
            }

            return await _store.ApplyAsync(reading, cancellationToken);
        }

        public Task MarkStaleAsync(
            Guid projectId, Guid tagId, DateTimeOffset expectedMeasuredAt, CancellationToken cancellationToken = default) =>
            _store.MarkStaleAsync(projectId, tagId, expectedMeasuredAt, cancellationToken);
    }
}
