namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>The last GOOD value of a tag and the real UTC time at which that measurement was first received.</summary>
public sealed record ReliableTagValue(TagValue Value, DateTimeOffset MeasuredAt);
