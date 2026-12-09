using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.Historian.Ingest;

/// <summary>
/// Settings of asynchronous telemetry storage. The defaults cover NF-SC-02 (100 tags × 1 reading/s):
/// a queue of 10 000 readings holds about 100 s of telemetry while the database is briefly unavailable.
/// </summary>
public sealed class HistorianIngestOptions
{
    /// <summary>Maximum number of queued readings. When the queue is full, producers wait.</summary>
    public int QueueCapacity { get; set; } = 10_000;

    /// <summary>Maximum number of readings in one <c>AddRangeAsync</c> call.</summary>
    public int MaxBatchSize { get; set; } = 500;

    /// <summary>Longest time readings are collected before a batch is written, even when it is not full.</summary>
    public TimeSpan FlushInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Upper limit of the pause between retries of a failed write.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Longest time spent writing the rest of the queue on shutdown. Must be shorter than the host shutdown timeout (30 s).</summary>
    public TimeSpan ShutdownDrainTimeout { get; set; } = TimeSpan.FromSeconds(20);

    internal void Validate()
    {
        if (QueueCapacity < 1) throw new ArgumentOutOfRangeException(nameof(QueueCapacity));
        if (MaxBatchSize < 1) throw new ArgumentOutOfRangeException(nameof(MaxBatchSize));
        if (FlushInterval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(FlushInterval));
        if (MaxRetryDelay <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(MaxRetryDelay));
        if (ShutdownDrainTimeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(ShutdownDrainTimeout));
    }
}

