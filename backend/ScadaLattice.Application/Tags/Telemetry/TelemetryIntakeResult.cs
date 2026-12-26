using System.Diagnostics.CodeAnalysis;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>Outcome of one received reading: either a valid <see cref="Reading"/> or a <see cref="Rejection"/>.</summary>
public sealed class TelemetryIntakeResult
{
    private TelemetryIntakeResult(TagReading? reading, TelemetryRejection? rejection, bool outOfRange)
    {
        Reading = reading;
        Rejection = rejection;
        OutOfRange = outOfRange;
    }

    [MemberNotNullWhen(true, nameof(Reading))]
    [MemberNotNullWhen(false, nameof(Rejection))]
    public bool IsAccepted => Reading is not null;

    public TagReading? Reading { get; }

    public TelemetryRejection? Rejection { get; }

    /// <summary>
    /// True when the value of an accepted reading is outside the range of the tag. Its quality is then
    /// <see cref="TagQuality.Bad"/>, whatever the source sent (SC-S5).
    /// </summary>
    public bool OutOfRange { get; }

    internal static TelemetryIntakeResult Accepted(TagReading reading, bool outOfRange) => new(reading, null, outOfRange);

    internal static TelemetryIntakeResult Rejected(TelemetryRejection rejection) => new(null, rejection, false);
}
