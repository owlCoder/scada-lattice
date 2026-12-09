using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Ingest;
/// <summary>
/// Telemetry intake for the historian (SC-07, SC-04, SC-S5). Resolves each sample to a tag of the same project and
/// source, turns it into a <see cref="TagReading"/> with the platform receive time, and queues it for batched storage.
/// </summary>
/// <remarks>
/// <para>A tag is looked up only within (project, source), so a sample can never be stored under a tag of another
/// project or instance (SC-S4, AT-SC-01).</para>
/// <para>A value of the wrong type, a value outside the tag range and a missing value are stored as BAD, never as a
/// valid value (SC-S5). An unknown tag key is rejected and reported in the result.</para>
/// <para>Scoped: a long-running caller, such as the simulator runner, should create a DI scope per batch.</para>
/// </remarks>
public class IngestTelemetryHandler
{
    public const string UnknownTagReason = "UNKNOWN_TAG";
    public const string MissingTagKeyReason = "MISSING_TAG_KEY";
    public const string DuplicateTagReason = "DUPLICATE_TAG_IN_BATCH";

    private readonly ITagLookup _tags;
    private readonly ITelemetryIngestQueue _queue;
    private readonly TimeProvider _timeProvider;

    public IngestTelemetryHandler(ITagLookup tags, ITelemetryIngestQueue queue, TimeProvider timeProvider)
    {
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _queue = queue ?? throw new ArgumentNullException(nameof(queue));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<IngestTelemetryResult> HandleAsync(TelemetryBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(batch.Samples);

        // One receive time for the whole batch: the moment the platform got it, in UTC (+00:00).
        var receivedAt = _timeProvider.GetUtcNow().ToUniversalTime();

        // One lookup for the source instead of one per sample.
        var sourceTags = await _tags.ListAsync(batch.ProjectId, batch.SourceId, cancellationToken);
        var byKey = sourceTags.ToDictionary(tag => tag.Key, StringComparer.Ordinal);

        var queued = 0;
        var storedAsBad = 0;
        var rejected = new List<TelemetryRejection>();
        var seenTagIds = new HashSet<Guid>();

        foreach (var sample in batch.Samples)
        {
            if (sample is null || string.IsNullOrWhiteSpace(sample.TagKey))
            {
                rejected.Add(new TelemetryRejection(sample?.TagKey ?? string.Empty, MissingTagKeyReason));
                continue;
            }

            var tag = await ResolveTagAsync(batch, sample.TagKey, byKey, cancellationToken);
            if (tag is null)
            {
                rejected.Add(new TelemetryRejection(sample.TagKey, UnknownTagReason));
                continue;
            }

            // Two samples of one tag share (TagId, Sequence); the second would be dropped as a duplicate.
            if (!seenTagIds.Add(tag.Id))
            {
                rejected.Add(new TelemetryRejection(sample.TagKey, DuplicateTagReason));
                continue;
            }

            TagReading reading;
            bool lowered;
            try
            {
                (reading, lowered) = CreateReading(tag, sample, batch, receivedAt);
            }
            catch (TagException exception)
            {
                // For example a negative sequence or simulation time.
                rejected.Add(new TelemetryRejection(sample.TagKey, $"{exception.Code}"));
                continue;
            }

            await _queue.EnqueueAsync(reading, cancellationToken);
            queued++;
            if (lowered)
            {
                storedAsBad++;
            }
        }

        return new IngestTelemetryResult(queued, storedAsBad, rejected.AsReadOnly());
    }

    private async Task<TagDefinition?> ResolveTagAsync(
        TelemetryBatch batch,
        string key,
        IReadOnlyDictionary<string, TagDefinition> byKey,
        CancellationToken cancellationToken)
    {
        if (byKey.TryGetValue(key, out var tag))
        {
            return tag;
        }

        // The registry may normalize keys; ask it before calling the key unknown.
        try
        {
            return await _tags.FindAsync(batch.ProjectId, batch.SourceId, key, cancellationToken);
        }
        catch (InvalidTagKeyException)
        {
            return null;
        }
    }

    private static (TagReading Reading, bool LoweredToBad) CreateReading(
        TagDefinition tag,
        TelemetrySample sample,
        TelemetryBatch batch,
        DateTimeOffset receivedAt)
    {
        var value = sample.Value is { } simulatorValue ? ToTagValue(simulatorValue) : null;
        var quality = sample.Quality;
        var lowered = false;

        if (value is not null && value.DataType != tag.DataType)
        {
            // A value of another type is never stored as this tag's value.
            value = null;
            lowered = quality != TagQuality.Bad;
            quality = TagQuality.Bad;
        }
        else if (value is null && quality != TagQuality.Bad)
        {
            lowered = true;
            quality = TagQuality.Bad;
        }
        else if (value is not null && quality != TagQuality.Bad && tag.Range is not null && !tag.Range.Contains(value))
        {
            // Kept for diagnosis, but marked BAD so it cannot pass as valid.
            lowered = true;
            quality = TagQuality.Bad;
        }

        var reading = TagReading.Create(tag, value, quality, batch.Sequence, batch.SimulatedAt, receivedAt);
        return (reading, lowered);
    }

    private static TagValue ToTagValue(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Float => TagValue.Float(value.AsFloat()),
        SimulatorValueType.Integer => TagValue.Integer(value.AsInteger()),
        SimulatorValueType.Boolean => TagValue.Boolean(value.AsBoolean()),
        _ => throw new ArgumentOutOfRangeException(nameof(value), "Unknown simulator value type.")
    };
}
