namespace ScadaLattice.Domain.Audit;

/// <summary>One page of search results. <see cref="TotalCount"/> counts all matching events, not only this page.</summary>
public sealed record AuditEventPage(
    IReadOnlyList<AuditEvent> Items,
    int TotalCount,
    int Page,
    int PageSize);
