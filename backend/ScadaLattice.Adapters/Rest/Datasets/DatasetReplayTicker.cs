using ScadaLattice.Application.Datasets;

namespace ScadaLattice.Adapters.Rest.Datasets;

/// <summary>
/// Ticks the running dataset replays (SC-11). A replay owns no thread: it publishes the rows that have come due
/// whenever it is ticked, so this service ticks all of them a few times a second.
/// </summary>
/// <remarks>
/// The interval only decides how soon a due row goes out, not which rows go out or in what order: the replay
/// clock decides that, so a coarse tick publishes the same readings as a fine one.
/// </remarks>
public sealed class DatasetReplayTicker : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);

    private readonly DatasetReplayService _replays;
    private readonly ILogger<DatasetReplayTicker> _logger;
    private readonly TimeProvider _timeProvider;

    public DatasetReplayTicker(DatasetReplayService replays, ILogger<DatasetReplayTicker> logger, TimeProvider timeProvider)
    {
        _replays = replays;
        _logger = logger;
        _timeProvider = timeProvider;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, _timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var result = _replays.TickAll();
                foreach (var failure in result.Failures)
                {
                    // One replay that fails must not stop the others; it stays where it was.
                    _logger.LogError(failure, "A dataset replay failed to publish its rows.");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The application is stopping.
        }
    }
}