using System.Text;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Queries;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Adapters.Rest.Historian;

/// <summary>
/// Tag history (SC-07): readings with filters by time, instance and tag, aggregates, and CSV export.
/// Access is checked on the server by <see cref="GetTagHistoryHandler"/>; a project the caller cannot see answers 404.
/// </summary>
[ApiController]
[Route("api/v1/tags/history")]
public sealed class TagHistoryController : ControllerBase
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    private readonly GetTagHistoryHandler _handler;

    public TagHistoryController(GetTagHistoryHandler handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <summary>Raw readings or aggregated buckets of the requested tags.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(TagHistoryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TagHistoryResponse>> GetAsync(
        [FromQuery] TagHistoryQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        var result = await _handler.HandleAsync(parameters.ToRequest(), cancellationToken);
        return Ok(ToResponse(result));
    }

    /// <summary>
    /// Raw readings as CSV, with the same filters. A range with more readings than the limit is refused instead of
    /// being cut, so an export never silently misses rows.
    /// </summary>
    [HttpGet("export")]
    [Produces("text/csv")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportCsvAsync(
        [FromQuery] TagHistoryQueryParameters parameters,
        CancellationToken cancellationToken)
    {
        if (parameters.Aggregation != AggregationFunction.Raw)
        {
            throw new InvalidHistoryQueryException("aggregation", "CSV export contains raw readings only.");
        }

        var request = parameters.ToRequest() with { Limit = parameters.Limit ?? GetTagHistoryHandler.MaxLimit };
        var result = await _handler.HandleAsync(request, cancellationToken);
        if (result.Truncated)
        {
            throw new InvalidHistoryQueryException(
                "limit", $"The range has more than {result.Limit} readings. Narrow the range or the tags.");
        }

        var csv = TagHistoryCsvWriter.Write(result);
        var bytes = Utf8WithBom.GetPreamble().Concat(Utf8WithBom.GetBytes(csv)).ToArray();
        var fileName = $"tag-history-{result.Request.ProjectId:N}-{DateTime.UtcNow:yyyyMMddTHHmmssZ}.csv";
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    private static TagHistoryResponse ToResponse(TagHistoryResult result)
    {
        var keys = result.Tags.ToDictionary(tag => tag.Id, tag => tag.Key);

        return new TagHistoryResponse(
            result.Request.ProjectId,
            result.Request.InstanceId,
            CamelCase(result.Request.TimeField.ToString()),
            result.Request.Aggregation.ToString().ToLowerInvariant(),
            result.Limit,
            result.Truncated,
            result.Tags.Select(tag => new TagHistoryTagResponse(
                tag.Id,
                tag.Key,
                TagTokens.ToToken(tag.DataType),
                tag.Unit,
                TagTokens.ToToken(tag.SourceKind),
                tag.SourceId)).ToArray(),
            result.Readings.Select(reading => new TagHistoryReadingResponse(
                reading.TagId,
                keys.GetValueOrDefault(reading.TagId, string.Empty),
                ToJsonValue(reading.Value),
                TagTokens.ToToken(reading.Quality),
                reading.Sequence,
                reading.SimulatedAt.TotalSeconds,
                reading.ReceivedAt,
                TagTokens.ToToken(reading.SourceKind),
                reading.SourceId)).ToArray(),
            result.Buckets.Select(bucket => new TagHistoryBucketResponse(
                bucket.TagId,
                keys.GetValueOrDefault(bucket.TagId, string.Empty),
                bucket.BucketStartSimulated?.TotalSeconds,
                bucket.BucketStartUtc,
                bucket.Value,
                bucket.SampleCount,
                bucket.HasBadOrStale)).ToArray());
    }

    /// <summary>Number for float and integer tags, true/false for boolean tags, null for a BAD reading without value.</summary>
    private static object? ToJsonValue(TagValue? value) => value is null
        ? null
        : value.DataType switch
        {
            TagDataType.Float => value.AsFloat(),
            TagDataType.Integer => value.AsInteger(),
            TagDataType.Boolean => value.AsBoolean(),
            _ => null
        };

    /// <summary>camelCase token of an enum name, for example <c>simulatedAt</c>.</summary>
    private static string CamelCase(string name) =>
        name.Length > 0 ? char.ToLowerInvariant(name[0]) + name[1..] : name;
}