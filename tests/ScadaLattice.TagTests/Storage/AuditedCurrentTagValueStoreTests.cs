using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.TagTests.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

/// <summary>The audit wrapper passes the whole store contract, so it changes nothing but the audit.</summary>
public sealed class AuditedCurrentTagValueStoreContractTests : CurrentTagValueStoreContractTests
{
    protected override ICurrentTagValueStore Store { get; } = new AuditedCurrentTagValueStore(
        new InMemoryCurrentTagValueStore(),
        new InMemoryAuditEventRepository(),
        TimeProvider.System,
        NullLogger<AuditedCurrentTagValueStore>.Instance);
}

public sealed class AuditedCurrentTagValueStoreTests
{
    private readonly InMemoryAuditEventRepository _audit = new();
    private readonly FakeTimeProvider _time = new(TagExamples.ReceivedAt);
    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public async Task A_silent_source_is_recorded_once_when_its_value_becomes_stale()
    {
        var store = Audited(_audit);
        var monitor = Monitor(store);
        await store.ApplyAsync(TagExamples.Reading(_level, TagValue.Float(52.5)));
        await monitor.CheckOnceAsync();
        Assert.Empty(await EventsAsync());

        _time.Advance(TimeSpan.FromSeconds(31));
        await monitor.CheckOnceAsync();
        await monitor.CheckOnceAsync();

        var recorded = Assert.Single(await EventsAsync());
        Assert.Equal("tag.quality_change", recorded.Action);
        Assert.Equal(AuditCategory.Process, recorded.Category);
        Assert.Equal(AuditOutcome.Succeeded, recorded.Outcome);
        Assert.Equal(_time.GetUtcNow(), recorded.OccurredAt);
        Assert.Equal(TagExamples.InstanceA, recorded.InstanceId);
        Assert.Equal(_level.Id.ToString("D"), recorded.ResourceId);
        Assert.Null(recorded.ActorId);
        Assert.Equal("GOOD", Quality(recorded.PreviousState));
        Assert.Equal("STALE", Quality(recorded.NewState));
    }

    [Fact]
    public async Task A_value_that_becomes_stale_again_is_recorded_again()
    {
        var store = Audited(_audit);
        var monitor = Monitor(store);
        for (var sequence = 1; sequence <= 2; sequence++)
        {
            await store.ApplyAsync(TagExamples.Reading(
                _level, TagValue.Float(52.5), TagQuality.Good, sequence, sequence, _time.GetUtcNow()));
            _time.Advance(TimeSpan.FromSeconds(31));
            await monitor.CheckOnceAsync();
        }

        Assert.Equal(2, (await EventsAsync()).Count);
    }

    [Fact]
    public async Task Marking_an_already_stale_value_again_is_not_recorded()
    {
        var store = Audited(_audit);
        await store.ApplyAsync(TagExamples.Reading(_level, TagValue.Float(52.5)));

        await store.MarkStaleAsync(TagExamples.ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);
        await store.MarkStaleAsync(TagExamples.ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Single(await EventsAsync());
    }

    [Fact]
    public async Task A_value_with_a_new_measurement_is_not_recorded()
    {
        var store = Audited(_audit);
        await store.ApplyAsync(TagExamples.Reading(
            _level, TagValue.Float(52.5), receivedAt: TagExamples.ReceivedAt.AddSeconds(5)));

        await store.MarkStaleAsync(TagExamples.ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task A_csv_source_is_not_recorded_as_a_simulator_instance()
    {
        var store = Audited(_audit);
        var level = TagExamples.Level(sourceKind: TagSourceKind.Csv);
        await store.ApplyAsync(TagExamples.Reading(level, TagValue.Float(52.5)));

        await store.MarkStaleAsync(TagExamples.ProjectId, level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Null(Assert.Single(await EventsAsync()).InstanceId);
    }

    [Fact]
    public async Task A_value_becomes_stale_even_when_the_audit_is_unavailable()
    {
        var store = Audited(new UnavailableAudit());
        await store.ApplyAsync(TagExamples.Reading(_level, TagValue.Float(52.5)));

        await store.MarkStaleAsync(TagExamples.ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Equal(TagQuality.Stale, (await store.GetAsync(TagExamples.ProjectId, _level.Id))!.Quality);
    }

    private AuditedCurrentTagValueStore Audited(IAuditEventRepository audit) =>
        new(new InMemoryCurrentTagValueStore(), audit, _time, NullLogger<AuditedCurrentTagValueStore>.Instance);

    private StaleTagMonitor Monitor(ICurrentTagValueStore store) =>
        new(
            new ServiceCollection().AddSingleton(store).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _time,
            NullLogger<StaleTagMonitor>.Instance,
            Options.Create(new StaleTagOptions()));

    private async Task<IReadOnlyList<AuditEvent>> EventsAsync() =>
        (await _audit.QueryAsync(new AuditEventQuery(ProjectId: TagExamples.ProjectId))).Items;

    private static string? Quality(string? state)
    {
        using var json = JsonDocument.Parse(state!);
        return json.RootElement.GetProperty("quality").GetString();
    }

    private sealed class UnavailableAudit : IAuditEventRepository
    {
        public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Audit is unavailable.");

        public Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
