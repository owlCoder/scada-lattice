using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.Infrastructure.CurrentTagValues.Postgres;

/// <summary>
/// Row of the <c>tag_current_values</c> table: at most one per tag. The value has one column per type, so an integer
/// is stored exactly; all three are null when a BAD reading has no value.
/// </summary>
public sealed class TagCurrentValueRecord
{
    public Guid TagId { get; set; }

    public TagRecord Tag { get; set; } = null!;

    public double? ValueFloat { get; set; }

    public long? ValueInteger { get; set; }

    public bool? ValueBoolean { get; set; }

    /// <summary>Quality of the reading itself.</summary>
    public string ReadingQuality { get; set; } = string.Empty;

    /// <summary>Quality to show: the quality of the reading, or STALE.</summary>
    public string Quality { get; set; } = string.Empty;

    public long Sequence { get; set; }

    /// <summary>Simulation time in 100 ns ticks. Rounding it could make a new measurement look like a repeated one.</summary>
    public long SimulatedAtTicks { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }

    public DateTimeOffset MeasuredAt { get; set; }

    /// <summary>The last GOOD value, in the column of its type. All four are null when there was none.</summary>
    public double? ReliableValueFloat { get; set; }

    public long? ReliableValueInteger { get; set; }

    public bool? ReliableValueBoolean { get; set; }

    public DateTimeOffset? ReliableMeasuredAt { get; set; }
}
