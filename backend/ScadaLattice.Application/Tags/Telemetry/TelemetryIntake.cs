using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>
/// Telemetry intake (SC-04): turns every accepted reading into a valid <see cref="TagReading"/>.
/// The JSON message of specification 7.1 and the output of a simulator step pass the same check.
/// </summary>
/// <remarks>
/// Intake stores nothing. A bad reading is an expected outcome and is returned as a <see cref="TelemetryRejection"/>,
/// never thrown; only a failing tag registry or a cancellation throws. Intake does not check who is sending:
/// a channel open to clients must first check that the sender may write to the project.
/// </remarks>
public sealed class TelemetryIntake
{
    private readonly ITagLookup _tags;
    private readonly TimeProvider _timeProvider;

    public TelemetryIntake(ITagLookup tags, TimeProvider timeProvider)
    {
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>
    /// Checks one JSON message (UTF-8). Its <c>tagId</c> is the text key of the tag and <c>instanceId</c> its source.
    /// A <c>receivedAt</c> in the message is ignored.
    /// </summary>
    public Task<TelemetryIntakeResult> AcceptMessageAsync(
        ReadOnlyMemory<byte> utf8Json,
        CancellationToken cancellationToken = default)
    {
        var receivedAt = _timeProvider.GetUtcNow();
        return CheckAsync(TelemetryMessageFormat.Read(utf8Json), receivedAt, cancellationToken);
    }

    /// <summary>
    /// Checks the samples of one simulator step, each on its own: a rejected sample does not affect the others.
    /// Returns one result per sample, in the same order and with the same receive time. A sample carries neither
    /// quality nor unit, so its quality is GOOD and the unit is the one the tag declares.
    /// </summary>
    public async Task<IReadOnlyList<TelemetryIntakeResult>> AcceptStepAsync(
        Guid projectId,
        Guid instanceId,
        long sequence,
        TimeSpan simulatedAt,
        IReadOnlyList<TagSample> samples,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(samples);

        var receivedAt = _timeProvider.GetUtcNow();
        var results = new List<TelemetryIntakeResult>(samples.Count);
        foreach (var sample in samples)
        {
            var candidate = new TelemetryCandidate
            {
                ProjectId = projectId,
                SourceId = instanceId,
                TagKey = sample?.TagId,
                Quality = TagQuality.Good,
                Sequence = sequence,
                SimulatedAt = simulatedAt,
                ReadValue = sample is null ? null : dataType => ToTagValue(sample.Value, dataType)
            };
            results.Add(await CheckAsync(candidate, receivedAt, cancellationToken));
        }

        return results.AsReadOnly();
    }

    private static TagValue? ToTagValue(SimulatorValue value, TagDataType dataType)
    {
        var translated = SimulatorValueMapper.ToTagValue(value);
        return translated.DataType == dataType ? translated : null;
    }

    /// <summary>The one check behind both inputs.</summary>
    private async Task<TelemetryIntakeResult> CheckAsync(
        TelemetryCandidate candidate,
        DateTimeOffset receivedAt,
        CancellationToken cancellationToken)
    {
        var problem = candidate.Problem ?? CheckFields(candidate);
        if (problem is not null)
        {
            return Reject(problem);
        }

        var tag = await _tags.FindAsync(
            candidate.ProjectId!.Value, candidate.SourceId!.Value, candidate.TagKey!, cancellationToken);
        if (tag is null)
        {
            return Reject(new(TelemetryRejectionCodes.TagNotFound, "tagId", "The source has no such tag in this project."));
        }

        if (candidate.CarriesUnit && !string.Equals(NormalizeUnit(candidate.Unit), tag.Unit, StringComparison.Ordinal))
        {
            return Reject(new(TelemetryRejectionCodes.UnitMismatch, "unit", "The unit differs from the unit of the tag."));
        }

        var value = candidate.ReadValue?.Invoke(tag.DataType);
        if (value is null && candidate.ReadValue is not null)
        {
            return Reject(new(
                TelemetryRejectionCodes.ValueTypeMismatch,
                "value",
                $"The tag takes a value of type {TagTokens.ToToken(tag.DataType)}."));
        }

        // SC-S5: the measurement is kept, so nothing is lost silently, but it can never pass as a valid value.
        var outOfRange = value is not null && tag.Range is not null && !tag.Range.Contains(value);
        var quality = outOfRange ? TagQuality.Bad : candidate.Quality!.Value;
        var reading = TagReading.Create(
            tag, value, quality, candidate.Sequence!.Value, candidate.SimulatedAt!.Value, receivedAt);
        return TelemetryIntakeResult.Accepted(reading, outOfRange);

        TelemetryIntakeResult Reject(TelemetryProblem reason) =>
            TelemetryIntakeResult.Rejected(new TelemetryRejection(
                reason.Code,
                reason.Field,
                reason.Message,
                receivedAt,
                candidate.ProjectId,
                candidate.SourceId,
                IsValidKey(candidate.TagKey) ? candidate.TagKey : null,
                candidate.Sequence,
                candidate.SimulatedAt));
    }

    /// <summary>Rules that need no tag. Called only when every field could be read.</summary>
    private static TelemetryProblem? CheckFields(TelemetryCandidate candidate)
    {
        if (candidate.ProjectId == Guid.Empty)
        {
            return new(TelemetryRejectionCodes.MessageInvalid, "projectId", "The identifier is empty.");
        }

        if (candidate.SourceId == Guid.Empty)
        {
            return new(TelemetryRejectionCodes.MessageInvalid, "instanceId", "The identifier is empty.");
        }

        if (!IsValidKey(candidate.TagKey))
        {
            return new(TelemetryRejectionCodes.TagKeyInvalid, "tagId", "The tag id is not a valid tag key.");
        }

        if (candidate.Sequence < 0)
        {
            return new(TelemetryRejectionCodes.MessageInvalid, "sequence", "The sequence cannot be negative.");
        }

        if (candidate.SimulatedAt < TimeSpan.Zero)
        {
            return new(TelemetryRejectionCodes.MessageInvalid, "simulatedAtSeconds", "The simulation time cannot be negative.");
        }

        if (candidate.Quality == TagQuality.Stale)
        {
            return new(TelemetryRejectionCodes.QualityInvalid, "quality", "Only the platform decides that a value is STALE.");
        }

        if (candidate.ReadValue is null && candidate.Quality != TagQuality.Bad)
        {
            return new(TelemetryRejectionCodes.ValueRequired, "value", "Only a BAD reading may have no value.");
        }

        return null;
    }

    private static bool IsValidKey(string? key)
    {
        try
        {
            TagKeyRules.Require(key);
            return true;
        }
        catch (InvalidTagKeyException)
        {
            return false;
        }
    }

    /// <summary>The same normalization the tag definition applies to its own unit.</summary>
    private static string? NormalizeUnit(string? unit) => string.IsNullOrWhiteSpace(unit) ? null : unit.Trim();
}
