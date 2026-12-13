using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Adapters.Rest.Events;

/// <summary>
/// Query string of GET /api/v1/events. Values are read as text and converted in <see cref="ToQuery"/>, so a malformed
/// value is reported as an invalid audit query, the same as a value that is out of range.
/// </summary>
public sealed class SearchEventsRequest
{
    private static readonly string[] TimeFormats =
    {
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"
    };

    /// <summary>Required. Project whose events are searched.</summary>
    [FromQuery(Name = "projectId")]
    public string? ProjectId { get; init; }

    /// <summary>SECURITY, CONFIGURATION or PROCESS.</summary>
    [FromQuery(Name = "category")]
    public string? Category { get; init; }

    /// <summary>User who performed the action.</summary>
    [FromQuery(Name = "actorId")]
    public string? ActorId { get; init; }

    /// <summary>Simulator instance the event concerns.</summary>
    [FromQuery(Name = "instanceId")]
    public string? InstanceId { get; init; }

    /// <summary>Start of the time range, inclusive. ISO 8601; a value without an offset is UTC.</summary>
    [FromQuery(Name = "from")]
    public string? From { get; init; }

    /// <summary>End of the time range, exclusive. ISO 8601; a value without an offset is UTC.</summary>
    [FromQuery(Name = "to")]
    public string? To { get; init; }

    /// <summary>Identifier shared by every event of one request.</summary>
    [FromQuery(Name = "correlationId")]
    public string? CorrelationId { get; init; }

    /// <summary>Page number, starting at 1. Default 1.</summary>
    [FromQuery(Name = "page")]
    public string? Page { get; init; }

    /// <summary>Events per page, 1 to 200. Default 50.</summary>
    [FromQuery(Name = "pageSize")]
    public string? PageSize { get; init; }

    /// <summary>Throws <see cref="InvalidAuditQueryException"/> when a value has the wrong format.</summary>
    public AuditEventQuery ToQuery()
    {
        var page = ParseNumber(Page, "page") ?? 1;
        var pageSize = ParseNumber(PageSize, "pageSize") ?? AuditEventQuery.DefaultPageSize;

        // The stores compute the number of skipped events as an int, which a huge page number would overflow.
        if ((page - 1L) * pageSize > int.MaxValue)
        {
            throw new InvalidAuditQueryException("page is too large.");
        }

        return new AuditEventQuery(
            ProjectId: ParseId(ProjectId, "projectId"),
            Category: ParseCategory(Category),
            ActorId: ParseText(ActorId, "actorId"),
            InstanceId: ParseId(InstanceId, "instanceId"),
            From: ParseTime(From, "from"),
            To: ParseTime(To, "to"),
            CorrelationId: ParseText(CorrelationId, "correlationId"),
            Page: page,
            PageSize: pageSize);
    }

    // Stored identifiers never contain control characters, and PostgreSQL fails on a null character.
    private static string? ParseText(string? value, string name) =>
        value is not null && value.Any(char.IsControl)
            ? throw new InvalidAuditQueryException($"{name} cannot contain control characters.")
            : value;

    private static Guid? ParseId(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        return Guid.TryParseExact(value, "D", out var id)
            ? id
            : throw new InvalidAuditQueryException($"{name} must be a UUID.");
    }

    // Enum.Parse is not used because it would also accept numbers such as "0".
    private static AuditCategory? ParseCategory(string? value) => value switch
    {
        null => null,
        "SECURITY" => AuditCategory.Security,
        "CONFIGURATION" => AuditCategory.Configuration,
        "PROCESS" => AuditCategory.Process,
        _ => throw new InvalidAuditQueryException("category must be SECURITY, CONFIGURATION or PROCESS.")
    };

    private static DateTimeOffset? ParseTime(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        // Without AssumeUniversal, a value with no offset would depend on the server's time zone.
        return DateTimeOffset.TryParseExact(
            value, TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time)
            ? time
            : throw new InvalidAuditQueryException($"{name} must be an ISO 8601 time, for example 2026-10-08T12:00:00Z.");
    }

    private static int? ParseNumber(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new InvalidAuditQueryException($"{name} must be a whole number.");
    }
}
