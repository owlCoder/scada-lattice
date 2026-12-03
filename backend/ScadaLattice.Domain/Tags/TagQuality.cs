namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Quality of a reading (specification 6.1). <see cref="Good"/> is a valid reading, <see cref="Uncertain"/> an estimate
/// or suspicious data, <see cref="Bad"/> an invalid reading, and <see cref="Stale"/> a value older than the freshness limit.
/// Stale does not mean the physical state is unchanged. When a value becomes stale is decided by the quality rules, not here.
/// </summary>
public enum TagQuality
{
    Good,
    Uncertain,
    Bad,
    Stale
}
