using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>
/// A reading before it is checked, in the one form both inputs are turned into. A null member could not be read;
/// <see cref="Problem"/> then says why.
/// </summary>
internal sealed record TelemetryCandidate
{
    public Guid? ProjectId { get; init; }

    public Guid? SourceId { get; init; }

    /// <summary>Text tag id as it was sent; not checked yet.</summary>
    public string? TagKey { get; init; }

    public TagQuality? Quality { get; init; }

    public long? Sequence { get; init; }

    public TimeSpan? SimulatedAt { get; init; }

    /// <summary>
    /// Reads the value as the type of the tag, or returns null when it is of another type.
    /// Null when the reading has no value.
    /// </summary>
    public Func<TagDataType, TagValue?>? ReadValue { get; init; }

    /// <summary>False for an input that cannot carry a unit, so there is nothing to compare.</summary>
    public bool CarriesUnit { get; init; }

    public string? Unit { get; init; }

    /// <summary>The first problem found while reading the input, or null.</summary>
    public TelemetryProblem? Problem { get; init; }
}

internal sealed record TelemetryProblem(string Code, string Field, string Message);
