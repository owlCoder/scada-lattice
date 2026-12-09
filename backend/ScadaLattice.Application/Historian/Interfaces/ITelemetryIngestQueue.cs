using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Interfaces;
/// <summary>
/// Port through which telemetry intake hands readings to the historian (SC-07, NF-SC-02).
/// The implementation stores them asynchronously, in batches, through <see cref="ITagReadingRepository.AddRangeAsync"/>.
/// </summary>
public interface ITelemetryIngestQueue
{
    /// <summary>
    /// Queues a reading for storage. When the queue is full the call waits (backpressure):
    /// a reading is never dropped silently.
    /// </summary>
    /// <exception cref="System.Threading.Channels.ChannelClosedException">The application is shutting down and the queue no longer accepts readings.</exception>
    ValueTask EnqueueAsync(TagReading reading, CancellationToken cancellationToken = default);
}
