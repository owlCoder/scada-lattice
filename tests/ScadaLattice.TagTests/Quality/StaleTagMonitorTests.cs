using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

public sealed class StaleTagMonitorTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly InMemoryCurrentTagValueStore _store = new();
    private readonly FakeTimeProvider _time = new(TagExamples.ReceivedAt);
    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public async Task A_value_becomes_stale_when_no_reading_arrives_within_the_limit()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        _time.Advance(TimeSpan.FromSeconds(31));

        await Monitor(_store).CheckOnceAsync();

        Assert.Equal(TagQuality.Stale, await QualityAsync());
    }

    [Fact]
    public async Task A_value_within_the_limit_stays_good()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        _time.Advance(TimeSpan.FromSeconds(30));

        await Monitor(_store).CheckOnceAsync();

        Assert.Equal(TagQuality.Good, await QualityAsync());
    }

    [Fact]
    public async Task A_frozen_sensor_becomes_stale_although_its_messages_keep_arriving()
    {
        await _store.ApplyAsync(Level(sequence: 1, simulatedAtSeconds: 1));
        for (var sequence = 2; sequence <= 7; sequence++)
        {
            _time.Advance(Interval);
            await _store.ApplyAsync(Level(sequence, simulatedAtSeconds: 1));
        }

        _time.Advance(TimeSpan.FromSeconds(1));
        await Monitor(_store).CheckOnceAsync();

        Assert.Equal(TagQuality.Stale, await QualityAsync());
    }

    [Fact]
    public async Task Dataset_rows_with_the_same_timestamp_do_not_make_a_value_stale()
    {
        await _store.ApplyAsync(Level(sequence: 1, simulatedAtSeconds: 1));
        await _store.ApplyAsync(Level(sequence: 2, simulatedAtSeconds: 1));
        _time.Advance(TimeSpan.FromSeconds(1));

        await Monitor(_store).CheckOnceAsync();

        Assert.Equal(TagQuality.Good, await QualityAsync());
    }

    [Fact]
    public async Task A_silent_source_whose_last_reading_was_bad_shows_stale_and_keeps_the_bad_reading()
    {
        await _store.ApplyAsync(TagExamples.Reading(_level, null, TagQuality.Bad, receivedAt: _time.GetUtcNow()));
        _time.Advance(TimeSpan.FromSeconds(31));

        await Monitor(_store).CheckOnceAsync();

        var current = await _store.GetAsync(_level.ProjectId, _level.Id);
        Assert.Equal(TagQuality.Stale, current!.Quality);
        Assert.Equal(TagQuality.Bad, current.Reading.Quality);
    }

    [Fact]
    public async Task A_frozen_sensor_that_sends_during_the_check_is_still_marked_stale()
    {
        await _store.ApplyAsync(Level(sequence: 1, simulatedAtSeconds: 1));
        _time.Advance(TimeSpan.FromSeconds(31));
        var repeat = Level(sequence: 2, simulatedAtSeconds: 1);

        await Monitor(new TestStore(_store, arrivesAfterList: repeat)).CheckOnceAsync();

        var current = await _store.GetAsync(_level.ProjectId, _level.Id);
        Assert.Equal(repeat, current!.Reading);
        Assert.Equal(TagQuality.Stale, current.Quality);
    }

    [Fact]
    public async Task A_new_reading_after_stale_makes_the_value_good_again()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        _time.Advance(TimeSpan.FromSeconds(31));
        await Monitor(_store).CheckOnceAsync();

        await _store.ApplyAsync(Level(sequence: 2));
        await Monitor(_store).CheckOnceAsync();

        Assert.Equal(TagQuality.Good, await QualityAsync());
    }

    [Fact]
    public async Task A_reading_that_arrives_during_the_check_is_not_marked_stale()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        _time.Advance(TimeSpan.FromSeconds(31));
        var fresh = Level(sequence: 2);

        await Monitor(new TestStore(_store, arrivesAfterList: fresh)).CheckOnceAsync();

        Assert.Equal(CurrentTagValue.Of(fresh), await _store.GetAsync(_level.ProjectId, _level.Id));
    }

    [Fact]
    public async Task The_running_monitor_marks_a_silent_source_stale_without_any_new_message()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        var monitor = Monitor(_store);
        await monitor.StartAsync(CancellationToken.None);

        _time.Advance(TimeSpan.FromSeconds(35));

        await WaitUntilAsync(async () => await QualityAsync() == TagQuality.Stale);
        await monitor.StopAsync(CancellationToken.None);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_failed_check_is_logged_and_does_not_stop_the_monitor(bool databaseTimeout)
    {
        await _store.ApplyAsync(Level(sequence: 1));
        Exception failure = databaseTimeout
            ? new TaskCanceledException("Query timed out.")
            : new InvalidOperationException("Store unavailable.");
        var store = new TestStore(_store, firstListFailure: failure);
        var logger = new ErrorCountingLogger();
        var monitor = Monitor(store, logger);
        await monitor.StartAsync(CancellationToken.None);

        _time.Advance(Interval);
        await WaitUntilAsync(() => Task.FromResult(logger.Errors == 1));
        _time.Advance(TimeSpan.FromSeconds(30));

        await WaitUntilAsync(async () => await QualityAsync() == TagQuality.Stale);
        Assert.False(monitor.ExecuteTask!.IsCompleted);
        await monitor.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_monitor_stops_with_the_host()
    {
        var monitor = Monitor(_store);
        await monitor.StartAsync(CancellationToken.None);

        await monitor.StopAsync(CancellationToken.None);

        Assert.True(monitor.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_check_that_fails_because_the_host_stops_ends_the_monitor_quietly()
    {
        var logger = new ErrorCountingLogger();
        var monitor = Monitor(new FailsWhenStopped(), logger);
        await monitor.StartAsync(CancellationToken.None);
        _time.Advance(Interval);

        await monitor.StopAsync(CancellationToken.None);

        Assert.True(monitor.ExecuteTask!.IsCompletedSuccessfully);
        Assert.Equal(0, logger.Errors);
    }

    [Fact]
    public void The_limit_and_the_interval_must_be_positive()
    {
        var logger = NullLogger<StaleTagMonitor>.Instance;

        Assert.Throws<ArgumentOutOfRangeException>(() => new StaleTagMonitor(Scopes(_store), _time, logger, Options(TimeSpan.Zero, Interval)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new StaleTagMonitor(Scopes(_store), _time, logger, Options(Limit, TimeSpan.Zero)));
    }

    [Fact]
    public async Task The_monitor_is_registered_as_a_hosted_service_and_uses_a_scoped_store_one_scope_per_pass()
    {
        await _store.ApplyAsync(Level(sequence: 1));
        var storesCreated = 0;
        var services = new ServiceCollection();
        services.AddOptions(); // The web host registers options and logging itself.
        services.AddScoped<ICurrentTagValueStore>(_ =>
        {
            Interlocked.Increment(ref storesCreated);
            return _store;
        });
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddHostedService<StaleTagMonitor>();
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        var monitor = Assert.IsType<StaleTagMonitor>(Assert.Single(provider.GetServices<IHostedService>()));
        await monitor.CheckOnceAsync();
        _time.Advance(TimeSpan.FromSeconds(31));
        await monitor.CheckOnceAsync();

        Assert.Equal(2, storesCreated);
        Assert.Equal(TagQuality.Stale, await QualityAsync());
        Assert.Equal(TimeSpan.FromSeconds(30), provider.GetRequiredService<IOptions<StaleTagOptions>>().Value.FreshnessLimit);
    }

    private StaleTagMonitor Monitor(ICurrentTagValueStore store, ILogger<StaleTagMonitor>? logger = null) =>
        new(Scopes(store), _time, logger ?? NullLogger<StaleTagMonitor>.Instance, Options(Limit, Interval));

    private static IServiceScopeFactory Scopes(ICurrentTagValueStore store) =>
        new ServiceCollection().AddSingleton(store).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static IOptions<StaleTagOptions> Options(TimeSpan limit, TimeSpan interval) =>
        Microsoft.Extensions.Options.Options.Create(new StaleTagOptions { FreshnessLimit = limit, CheckInterval = interval });

    private TagReading Level(long sequence, double? simulatedAtSeconds = null) =>
        TagExamples.Reading(
            _level,
            TagValue.Float(52.5),
            TagQuality.Good,
            sequence,
            simulatedAtSeconds ?? sequence,
            receivedAt: _time.GetUtcNow());

    private async Task<TagQuality> QualityAsync() =>
        (await _store.GetAsync(_level.ProjectId, _level.Id))!.Quality;

    /// <summary>
    /// The running monitor works on its own task. Waits in real time until it has done its work; the generous
    /// deadline is only reached when the test fails, so a slow machine does not fail it.
    /// </summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!await condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The monitor did not act in time.");
            await Task.Delay(10);
        }
    }

    private sealed class ErrorCountingLogger : ILogger<StaleTagMonitor>
    {
        private int _errors;

        public int Errors => Volatile.Read(ref _errors);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Interlocked.Increment(ref _errors);
            }
        }
    }

    /// <summary>
    /// A store whose list waits until the host stops and then fails with an error that is not a cancellation,
    /// as a database client does when its connection is closed during shutdown.
    /// </summary>
    private sealed class FailsWhenStopped : ICurrentTagValueStore
    {
        public async Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }

            throw new InvalidOperationException("Connection closed.");
        }

        public Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task MarkStaleAsync(
            Guid projectId, Guid tagId, DateTimeOffset expectedMeasuredAt, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    /// <summary>
    /// A store that can fail the first list as if it were briefly unavailable,
    /// or let a new reading arrive right after the monitor has read the list.
    /// </summary>
    private sealed class TestStore : ICurrentTagValueStore
    {
        private readonly ICurrentTagValueStore _inner;
        private readonly Exception? _firstListFailure;
        private readonly TagReading? _arrivesAfterList;
        private int _lists;

        public TestStore(ICurrentTagValueStore inner, Exception? firstListFailure = null, TagReading? arrivesAfterList = null)
        {
            _inner = inner;
            _firstListFailure = firstListFailure;
            _arrivesAfterList = arrivesAfterList;
        }

        public async Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _lists) == 1 && _firstListFailure is not null)
            {
                throw _firstListFailure;
            }

            var listed = await _inner.ListAsync(cancellationToken);
            if (_arrivesAfterList is not null)
            {
                await _inner.ApplyAsync(_arrivesAfterList, cancellationToken);
            }

            return listed;
        }

        public Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
            _inner.GetAsync(projectId, tagId, cancellationToken);

        public Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default) =>
            _inner.ApplyAsync(reading, cancellationToken);

        public Task MarkStaleAsync(
            Guid projectId, Guid tagId, DateTimeOffset expectedMeasuredAt, CancellationToken cancellationToken = default) =>
            _inner.MarkStaleAsync(projectId, tagId, expectedMeasuredAt, cancellationToken);
    }
}
