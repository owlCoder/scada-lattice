using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Application.Tags.Quality;

/// <summary>
/// Background check (AT-SC-07): every interval, values whose measurement is older than the freshness limit
/// (<see cref="StaleRule.IsStale"/>) are marked stale, so a silent source or a frozen sensor shows STALE
/// without any new message. Registered with <c>AddHostedService&lt;StaleTagMonitor&gt;()</c>; its settings are
/// <see cref="StaleTagOptions"/>. Each pass resolves <see cref="ICurrentTagValueStore"/> in its own scope, so a store
/// registered as scoped (a database context) is fresh for every pass and never held for the life of the app.
/// </summary>
public sealed class StaleTagMonitor : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StaleTagMonitor> _logger;
    private readonly TimeSpan _freshnessLimit;
    private readonly TimeSpan _interval;

    public StaleTagMonitor(
        IServiceScopeFactory scopes,
        TimeProvider timeProvider,
        ILogger<StaleTagMonitor> logger,
        IOptions<StaleTagOptions> options)
    {
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentNullException.ThrowIfNull(options);
        _freshnessLimit = options.Value.FreshnessLimit;
        _interval = options.Value.CheckInterval;
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_freshnessLimit, TimeSpan.Zero, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(_interval, TimeSpan.Zero, nameof(options));
    }

    /// <summary>
    /// One pass over every current value. A value that got a new measurement during the pass is left alone,
    /// because the store compares <see cref="CurrentTagValue.MeasuredAt"/>.
    /// </summary>
    public async Task CheckOnceAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ICurrentTagValueStore>();
        var now = _timeProvider.GetUtcNow();
        foreach (var value in await store.ListAsync(cancellationToken))
        {
            if (StaleRule.IsStale(value, now, _freshnessLimit))
            {
                await store.MarkStaleAsync(
                    value.Reading.ProjectId, value.Reading.TagId, value.MeasuredAt, cancellationToken);
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_interval, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await CheckOnceAsync(stoppingToken);
                }
                catch (Exception) when (stoppingToken.IsCancellationRequested)
                {
                    // The host is stopping, so a pass cut short, whatever it throws, is not an error.
                    return;
                }
                catch (Exception exception)
                {
                    // A failed pass (the store is briefly unavailable, or a query timed out, which also throws
                    // OperationCanceledException) must not stop the monitor. The next tick tries again.
                    _logger.LogError(exception, "The stale tag check failed; it runs again in {Interval}.", _interval);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown.
        }
    }
}
