using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.Historian.Ingest;

/// <summary>
/// Bounded in-memory queue between telemetry intake and <see cref="HistorianIngestWorker"/>.
/// Many producers, one reader. When the queue is full, a write waits instead of dropping the reading.
/// </summary>
public sealed class ChannelTelemetryIngestQueue : ITelemetryIngestQueue
{
    private readonly Channel<TagReading> _channel;

    public ChannelTelemetryIngestQueue(HistorianIngestOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _channel = Channel.CreateBounded<TagReading>(new BoundedChannelOptions(options.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    /// <summary>Number of readings waiting to be stored (for diagnostics and load tests).</summary>
    public int PendingCount => _channel.Reader.Count;

    public ValueTask EnqueueAsync(TagReading reading, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return _channel.Writer.WriteAsync(reading, cancellationToken);
    }

    internal ChannelReader<TagReading> Reader => _channel.Reader;

    /// <summary>Closes the queue to new readings; readings already queued can still be read.</summary>
    internal void Complete() => _channel.Writer.TryComplete();
}
