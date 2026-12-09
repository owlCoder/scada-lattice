using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.Historian.Ingest;
/// The only reader of the queue: collects readings up to <see cref="HistorianIngestOptions.MaxBatchSize"/> or until
/// <see cref="HistorianIngestOptions.FlushInterval"/> passes, and stores them with one <c>AddRangeAsync</c> call.
/// </summary>
/// <remarks>
/// A failed write is retried with a growing pause until it succeeds. This is safe because the repository ignores
/// duplicates by (TagId, Sequence). While the database is unavailable the queue fills and producers wait, so nothing
/// is lost silently. Each attempt gets a new DI scope, so a DbContext never carries leftover entities after a failure.
/// A single reader also means the historian never writes in parallel, so there is no race on the unique index.
/// </remarks>
public sealed class HistorianIngestWorker(
    ChannelTelemetryIngestQueue queue,
    IServiceScopeFactory scopeFactory,
    HistorianIngestOptions options,
    ILogger<HistorianIngestWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<TagReading>(options.MaxBatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            await FillBatchAsync(batch, stoppingToken);

            // The batch is cleared only after a successful write; if shutdown stopped the retries, it goes to the drain.
            if (batch.Count > 0 && await TryWriteUntilCancelledAsync(batch, stoppingToken))
            {
                batch.Clear();
            }
        }

        await DrainOnShutdownAsync(batch);
    }

    private async Task FillBatchAsync(List<TagReading> batch, CancellationToken stoppingToken)
    {
        var reader = queue.Reader;
        try
        {
            // With no readings there is no deadline: wait for the first one.
            if (batch.Count == 0 && !await reader.WaitToReadAsync(stoppingToken))
            {
                return;
            }

            using var window = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            window.CancelAfter(options.FlushInterval);

            while (batch.Count < options.MaxBatchSize)
            {
                while (batch.Count < options.MaxBatchSize && reader.TryRead(out var reading))
                {
                    batch.Add(reading);
                }

                if (batch.Count >= options.MaxBatchSize || !await reader.WaitToReadAsync(window.Token))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // FlushInterval passed or shutdown started: write what has been collected.
        }
    }

    private async Task<bool> TryWriteUntilCancelledAsync(IReadOnlyList<TagReading> batch, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var repository = scope.ServiceProvider.GetRequiredService<ITagReadingRepository>();
                await repository.AddRangeAsync(batch, cancellationToken);
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception exception)
            {
                var delay = RetryDelay(attempt);
                logger.LogWarning(
                    exception,
                    "Storing {Count} readings in the historian failed (attempt {Attempt}). Retrying in {Delay}. {Pending} readings are queued.",
                    batch.Count, attempt, delay, queue.PendingCount);

                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }
        }
    }

    private async Task DrainOnShutdownAsync(List<TagReading> unwritten)
    {
        queue.Complete();

        var remaining = new List<TagReading>(unwritten);
        while (queue.Reader.TryRead(out var reading))
        {
            remaining.Add(reading);
        }

        if (remaining.Count == 0)
        {
            return;
        }

        using var deadline = new CancellationTokenSource(options.ShutdownDrainTimeout);
        var written = 0;
        foreach (var chunk in remaining.Chunk(options.MaxBatchSize))
        {
            if (!await TryWriteUntilCancelledAsync(chunk, deadline.Token))
            {
                break;
            }

            written += chunk.Length;
        }

        if (written < remaining.Count)
        {
            // Not a silent loss: the number of unstored readings is logged as an error.
            logger.LogError(
                "On shutdown {Lost} of {Total} queued historian readings were not stored.",
                remaining.Count - written, remaining.Count);
        }
        else
        {
            logger.LogInformation("On shutdown {Total} queued historian readings were stored.", written);
        }
    }

    private TimeSpan RetryDelay(int attempt)
    {
        // 200 ms, 400 ms, 800 ms ... up to MaxRetryDelay.
        var milliseconds = 200 * Math.Pow(2, Math.Min(attempt - 1, 10));
        return TimeSpan.FromMilliseconds(Math.Min(milliseconds, options.MaxRetryDelay.TotalMilliseconds));
    }
}
