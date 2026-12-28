using System.Text.Json;
using Microsoft.Extensions.Logging;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

/// <summary>
/// Adds the SC-09 audit event <c>tag.quality_change</c> to a current value store: one event each time a value
/// becomes STALE. Everything else goes straight to the inner store, whose behaviour does not change.
/// </summary>
public sealed class AuditedCurrentTagValueStore : ICurrentTagValueStore
{
    public const string QualityChangeAction = "tag.quality_change";

    private readonly ICurrentTagValueStore _inner;
    private readonly IAuditEventRepository _audit;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuditedCurrentTagValueStore> _logger;

    public AuditedCurrentTagValueStore(
        ICurrentTagValueStore inner,
        IAuditEventRepository audit,
        TimeProvider timeProvider,
        ILogger<AuditedCurrentTagValueStore> logger)
    {
        _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
        _inner.GetAsync(projectId, tagId, cancellationToken);

    public Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default) =>
        _inner.ListAsync(cancellationToken);

    public Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default) =>
        _inner.ApplyAsync(reading, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// The event is written only when the value was not stale before and is stale after, so neither a repeated check
    /// nor a new measurement that arrives in between is recorded as a change.
    /// </remarks>
    public async Task MarkStaleAsync(
        Guid projectId,
        Guid tagId,
        DateTimeOffset expectedMeasuredAt,
        CancellationToken cancellationToken = default)
    {
        var before = await _inner.GetAsync(projectId, tagId, cancellationToken).ConfigureAwait(false);
        await _inner.MarkStaleAsync(projectId, tagId, expectedMeasuredAt, cancellationToken).ConfigureAwait(false);
        if (before is null || before.Quality == TagQuality.Stale)
        {
            return;
        }

        var after = await _inner.GetAsync(projectId, tagId, cancellationToken).ConfigureAwait(false);
        if (after is null || after.Quality != TagQuality.Stale)
        {
            return;
        }

        try
        {
            await _audit.AppendAsync(ToEvent(before, after), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Showing STALE matters more than recording it, so an unavailable audit does not stop the check.
            _logger.LogError(exception, "The STALE quality of tag {TagId} was not recorded in the audit.", tagId);
        }
    }

    private AuditEvent ToEvent(CurrentTagValue before, CurrentTagValue after)
    {
        var id = Guid.NewGuid();
        return AuditEvent.Create(
            id,
            _timeProvider.GetUtcNow(),
            AuditCategory.Process,
            QualityChangeAction,
            AuditOutcome.Succeeded,
            correlationId: id.ToString("D"), // A background check belongs to no request.
            projectId: after.Reading.ProjectId,
            instanceId: after.Reading.SourceKind == TagSourceKind.Simulator ? after.Reading.SourceId : null,
            resourceId: after.Reading.TagId.ToString("D"),
            previousState: ToState(before),
            newState: ToState(after));
    }

    private static string ToState(CurrentTagValue value) =>
        JsonSerializer.Serialize(new { quality = TagTokens.ToToken(value.Quality), measuredAt = value.MeasuredAt });
}
