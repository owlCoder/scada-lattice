using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Queries;
/// <summary>
/// Reads tag history (SC-07) only after checking that the caller may read the project, the same way as
/// <see cref="GetProjectHandler"/>: a project the caller cannot see answers 404, so its existence is not revealed.
/// </summary>
/// <remarks>
/// Raw requests use <see cref="ITagReadingRepository.QueryRawAsync"/>; avg, min, max and count use
/// <see cref="ITagReadingRepository.QueryAggregatedAsync"/> and need a bucket size.
/// Denied and failed reads are audited; successful reads are not, because trend screens poll this endpoint.
/// </remarks>
public sealed class GetTagHistoryHandler
{
    public const int DefaultLimit = 10_000;
    public const int MaxLimit = 100_000;
    public const int MaxTags = 200;
    public const int MaxBuckets = 10_000;

    private const string AuditAction = "history.read";

    private readonly ITagReadingRepository _readings;
    private readonly ITagLookup _tags;
    private readonly IProjectRepository _projects;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;

    public GetTagHistoryHandler(
        ITagReadingRepository readings,
        ITagLookup tags,
        IProjectRepository projects,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization,
        IProjectAuditPort audit,
        ICorrelationContext correlation,
        TimeProvider timeProvider)
    {
        _readings = readings ?? throw new ArgumentNullException(nameof(readings));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _projects = projects ?? throw new ArgumentNullException(nameof(projects));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }
    public async Task<TagHistoryResult> HandleAsync(TagHistoryRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        await AuthorizeAsync(request.ProjectId, cancellationToken);

        var limit = Validate(request);
        var tags = await ResolveTagsAsync(request, cancellationToken);
        if (tags.Count == 0)
        {
            return new TagHistoryResult(request, tags, Array.Empty<TagReading>(), Array.Empty<AggregatedReading>(), limit, false);
        }

        var query = new HistoryQuery(
            ProjectId: request.ProjectId,
            TagIds: tags.Select(tag => tag.Id).ToArray(),
            SourceId: request.InstanceId,
            ReceivedFrom: request.ReceivedFrom?.ToUniversalTime(),
            ReceivedTo: request.ReceivedTo?.ToUniversalTime(),
            SimulatedFrom: request.SimulatedFrom,
            SimulatedTo: request.SimulatedTo,
            TimeField: request.TimeField,
            Aggregation: request.Aggregation,
            BucketSize: request.Aggregation == AggregationFunction.Raw ? null : request.BucketSize,
            // One extra row tells whether the result was cut.
            Limit: limit + 1);

        if (request.Aggregation == AggregationFunction.Raw)
        {
            var raw = await _readings.QueryRawAsync(query, cancellationToken);
            var truncated = raw.Count > limit;
            var readings = truncated ? raw.Take(limit).ToArray() : raw;
            return new TagHistoryResult(request, tags, readings, Array.Empty<AggregatedReading>(), limit, truncated);
        }

        var buckets = await _readings.QueryAggregatedAsync(query, cancellationToken);
        var ordered = buckets
            .OrderBy(bucket => bucket.BucketStartSimulated ?? TimeSpan.Zero)
            .ThenBy(bucket => bucket.BucketStartUtc ?? DateTimeOffset.MinValue)
            .ThenBy(bucket => bucket.TagId)
            .ToArray();
        return new TagHistoryResult(request, tags, Array.Empty<TagReading>(), ordered, limit, false);
    }

    private async Task AuthorizeAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await WriteAuditAsync(null, projectId, "DENIED", UnauthenticatedException.ErrorCode, cancellationToken);
            throw new UnauthenticatedException();
        }

        // Do not read or expose history of a project the caller cannot see.
        var allowed = await _authorization.IsAllowedAsync(userId, ProjectAction.Read, projectId, cancellationToken);
        if (!allowed)
        {
            await WriteAuditAsync(userId, projectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(projectId);
        }

        var project = projectId == Guid.Empty ? null : await _projects.GetAsync(projectId, cancellationToken);
        if (project is null)
        {
            await WriteAuditAsync(userId, projectId, "FAILED", ProjectNotFoundException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(projectId);
        }
    }

    private static int Validate(TagHistoryRequest request)
    {
        if (!Enum.IsDefined(request.TimeField))
        {
            throw new InvalidHistoryQueryException("timeField", "Time field must be simulatedAt or receivedAt.");
        }

        if (!Enum.IsDefined(request.Aggregation))
        {
            throw new InvalidHistoryQueryException("aggregation", "Aggregation must be raw, avg, min, max or count.");
        }

        if (request.InstanceId == Guid.Empty)
        {
            throw new InvalidHistoryQueryException("instanceId", "Instance identifier is invalid.");
        }

        var tagIds = request.TagIds ?? Array.Empty<Guid>();
        if (tagIds.Count > MaxTags)
        {
            throw new InvalidHistoryQueryException("tagId", $"At most {MaxTags} tags can be requested at once.");
        }

        if (tagIds.Any(id => id == Guid.Empty))
        {
            throw new InvalidHistoryQueryException("tagId", "Tag identifier is invalid.");
        }

        if (request.ReceivedFrom > request.ReceivedTo)
        {
            throw new InvalidHistoryQueryException("receivedFrom", "Start of the range must not be after its end.");
        }

        if (request.SimulatedFrom < TimeSpan.Zero || request.SimulatedTo < TimeSpan.Zero)
        {
            throw new InvalidHistoryQueryException("simulatedFromSeconds", "Simulation time cannot be negative.");
        }

        if (request.SimulatedFrom > request.SimulatedTo)
        {
            throw new InvalidHistoryQueryException("simulatedFromSeconds", "Start of the range must not be after its end.");
        }

        if (request.Aggregation != AggregationFunction.Raw)
        {
            if (request.BucketSize is not { } bucket || bucket <= TimeSpan.Zero)
            {
                throw new InvalidHistoryQueryException("bucketSeconds", "A positive bucket size is required for an aggregation.");
            }

            var range = request.TimeField == HistoryTimeField.SimulatedAt
                ? request.SimulatedTo - request.SimulatedFrom
                : request.ReceivedTo - request.ReceivedFrom;
            if (range is { } span && span.Ticks / bucket.Ticks > MaxBuckets)
            {
                throw new InvalidHistoryQueryException(
                    "bucketSeconds", $"The range would produce more than {MaxBuckets} buckets per tag. Use a larger bucket.");
            }
        }

        var limit = request.Limit ?? DefaultLimit;
        if (limit < 1 || limit > MaxLimit)
        {
            throw new InvalidHistoryQueryException("limit", $"Limit must be between 1 and {MaxLimit}.");
        }

        return limit;
    }

    private async Task<IReadOnlyList<TagDefinition>> ResolveTagsAsync(TagHistoryRequest request, CancellationToken cancellationToken)
    {
        var tagIds = request.TagIds ?? Array.Empty<Guid>();
        if (tagIds.Count == 0)
        {
            return await _tags.ListAsync(request.ProjectId, request.InstanceId, cancellationToken);
        }

        var tags = new List<TagDefinition>(tagIds.Count);
        foreach (var tagId in tagIds.Distinct())
        {
            // A tag of another project, or of another instance than the requested one, behaves as missing.
            var tag = await _tags.GetAsync(request.ProjectId, tagId, cancellationToken);
            if (tag is null || (request.InstanceId is { } instanceId && tag.SourceId != instanceId))
            {
                throw new HistoryTagNotFoundException(tagId);
            }

            tags.Add(tag);
        }

        return tags.AsReadOnly();
    }

    private Task WriteAuditAsync(
        string? actorId,
        Guid projectId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(new ProjectAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: AuditAction,
            ResourceId: projectId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId), cancellationToken);
}
