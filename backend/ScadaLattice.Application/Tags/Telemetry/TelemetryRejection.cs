namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>
/// Why a reading was rejected, with what is needed to record it. Nothing was changed.
/// Identifiers are what the sender claimed, not verified facts, and are null when they could not be read.
/// Neither <see cref="Message"/> nor any other member repeats malformed input, so the record is safe to log.
/// </summary>
/// <param name="Code">One of <see cref="TelemetryRejectionCodes"/>.</param>
/// <param name="Field">Message field that failed, for example <c>unit</c>, or <c>$</c> for the whole message.</param>
/// <param name="Message">Explanation for people. Does not contain submitted values.</param>
/// <param name="ReceivedAt">UTC time at which the platform received the reading.</param>
/// <param name="ProjectId">Claimed project.</param>
/// <param name="SourceId">Claimed source: the simulator instance.</param>
/// <param name="TagKey">Text tag id, only when it satisfies the tag key rules.</param>
/// <param name="Sequence">Sequence number sent by the source.</param>
/// <param name="SimulatedAt">Simulation time sent by the source.</param>
public sealed record TelemetryRejection(
    string Code,
    string Field,
    string Message,
    DateTimeOffset ReceivedAt,
    Guid? ProjectId,
    Guid? SourceId,
    string? TagKey,
    long? Sequence,
    TimeSpan? SimulatedAt);
