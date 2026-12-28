using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Adapters.Rest.Tags;

/// <summary>
/// Successful response body for GET /api/v1/projects/{projectId}/tags/current. The age of a value is ServerTime minus its MeasuredAt, so it
/// does not depend on the clock of the client.
/// </summary>
public sealed record CurrentTagsResponse(Guid ProjectId, DateTimeOffset ServerTime, IReadOnlyList<CurrentTagResponse> Tags);

/// <summary>
/// One tag with the fields of the telemetry message (7.1). Quality is GOOD, UNCERTAIN, BAD or STALE, and it is null
/// together with all value fields when no reading was accepted yet. Value can also be null for a BAD reading.
/// </summary>
public sealed record CurrentTagResponse(
    Guid TagId,
    string Key,
    string DataType,
    string Access,
    string? Unit,
    object? Min,
    object? Max,
    string SourceKind,
    Guid SourceId,
    object? Value,
    string? Quality,
    long? Sequence,
    double? SimulatedAtSeconds,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? MeasuredAt,
    LastReliableValueResponse? LastReliable)
{
    public static CurrentTagResponse From(CurrentTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);
        var definition = tag.Definition;
        var current = tag.Value;
        var reading = current?.Reading;
        return new CurrentTagResponse(
            definition.Id,
            definition.Key,
            TagTokens.ToToken(definition.DataType),
            TagTokens.ToToken(definition.Access),
            definition.Unit,
            ToJson(definition.Range?.Min),
            ToJson(definition.Range?.Max),
            TagTokens.ToToken(definition.SourceKind),
            definition.SourceId,
            ToJson(reading?.Value),
            current is null ? null : TagTokens.ToToken(current.Quality),
            reading?.Sequence,
            reading?.SimulatedAt.TotalSeconds,
            reading?.ReceivedAt,
            current?.MeasuredAt,
            current?.LastReliable is { } reliable
                ? new LastReliableValueResponse(ToJson(reliable.Value)!, reliable.MeasuredAt)
                : null);
    }

    /// <summary>A JSON number for float and integer, true or false for boolean.</summary>
    private static object? ToJson(TagValue? value) => value?.DataType switch
    {
        null => null,
        TagDataType.Float => value.AsFloat(),
        TagDataType.Integer => value.AsInteger(),
        TagDataType.Boolean => value.AsBoolean(),
        _ => throw new InvalidOperationException("Unknown tag data type.")
    };
}

/// <summary>
/// The last GOOD value and when it was measured. A BAD or UNCERTAIN reading does not overwrite it. For a STALE tag this
/// is the value to show, because its Value can be a BAD one.
/// </summary>
public sealed record LastReliableValueResponse(object Value, DateTimeOffset MeasuredAt);
