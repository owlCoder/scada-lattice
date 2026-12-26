namespace ScadaLattice.Domain.Audit;

/// <summary>
/// Search over stored audit events. Every filter that is set must match (AND); filters left null are ignored.
/// <see cref="From"/> is inclusive and <see cref="To"/> is exclusive. Results are ordered by event time,
/// newest first unless <see cref="NewestFirst"/> is false, and split into pages that start at 1.
/// </summary>
public sealed record AuditEventQuery(
    Guid? ProjectId = null,
    AuditCategory? Category = null,
    string? ActorId = null,
    Guid? InstanceId = null,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? CorrelationId = null,
    int Page = 1,
    int PageSize = AuditEventQuery.DefaultPageSize,
    bool NewestFirst = true)
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;

    /// <summary>Keeps (Page - 1) * PageSize inside the int range (10,000 * 200 = 2,000,000).</summary>
    public const int MaxPage = 10_000;

    /// <summary>Throws <see cref="InvalidAuditQueryException"/> when a value cannot be used.</summary>
    public void Validate()
    {
        if (Page < 1)
        {
            throw new InvalidAuditQueryException("Page must be 1 or greater.");
        }

        if (Page > MaxPage)
        {
            throw new InvalidAuditQueryException($"Page must not be greater than {MaxPage}.");
        }

        if (PageSize < 1 || PageSize > MaxPageSize)
        {
            throw new InvalidAuditQueryException($"Page size must be between 1 and {MaxPageSize}.");
        }

        if (ProjectId == Guid.Empty || InstanceId == Guid.Empty)
        {
            throw new InvalidAuditQueryException("A project or instance filter cannot be an empty id.");
        }

        if (Category is { } category && !Enum.IsDefined(category))
        {
            throw new InvalidAuditQueryException($"Unknown audit category '{category}'.");
        }

        if (ActorId is not null && string.IsNullOrWhiteSpace(ActorId))
        {
            throw new InvalidAuditQueryException("An actor filter cannot be blank.");
        }

        if (CorrelationId is not null && string.IsNullOrWhiteSpace(CorrelationId))
        {
            throw new InvalidAuditQueryException("A correlation id filter cannot be blank.");
        }

        if (From is { } from && To is { } to && from >= to)
        {
            throw new InvalidAuditQueryException("The start of the time range must be earlier than its end.");
        }
    }
}
