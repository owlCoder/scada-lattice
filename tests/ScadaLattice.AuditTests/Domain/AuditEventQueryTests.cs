using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Domain;

public sealed class AuditEventQueryTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_empty_query_is_valid_and_uses_the_defaults()
    {
        var query = new AuditEventQuery();

        query.Validate();

        Assert.Equal(1, query.Page);
        Assert.Equal(AuditEventQuery.DefaultPageSize, query.PageSize);
        Assert.True(query.NewestFirst);
    }

    [Fact]
    public void A_query_with_every_filter_is_valid()
    {
        new AuditEventQuery(
            ProjectId: Guid.NewGuid(),
            Category: AuditCategory.Security,
            ActorId: "operator-1",
            InstanceId: Guid.NewGuid(),
            From: Noon,
            To: Noon.AddHours(1),
            CorrelationId: "req-0001",
            Page: 2,
            PageSize: AuditEventQuery.MaxPageSize,
            NewestFirst: false).Validate();
    }

    [Fact]
    public void Paging_values_outside_the_range_are_rejected()
    {
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(Page: 0).Validate());
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(PageSize: 0).Validate());
        Assert.Throws<InvalidAuditQueryException>(
            () => new AuditEventQuery(PageSize: AuditEventQuery.MaxPageSize + 1).Validate());
        Assert.Throws<InvalidAuditQueryException>(
            () => new AuditEventQuery(Page: AuditEventQuery.MaxPage + 1).Validate());
    }

    [Fact]
    public void A_time_range_that_is_empty_or_backwards_is_rejected()
    {
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(From: Noon, To: Noon).Validate());
        Assert.Throws<InvalidAuditQueryException>(
            () => new AuditEventQuery(From: Noon.AddHours(1), To: Noon).Validate());
    }

    [Fact]
    public void Blank_text_filters_and_empty_ids_are_rejected()
    {
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(ActorId: " ").Validate());
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(CorrelationId: "").Validate());
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(ProjectId: Guid.Empty).Validate());
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(InstanceId: Guid.Empty).Validate());
        Assert.Throws<InvalidAuditQueryException>(() => new AuditEventQuery(Category: (AuditCategory)99).Validate());
    }

    [Fact]
    public void The_repository_port_can_only_add_and_search()
    {
        // SC-09: nobody holding the port may change or delete an audit event.
        var methods = typeof(IAuditEventRepository).GetMethods().Select(method => method.Name).OrderBy(name => name);

        Assert.Equal(new[] { "AppendAsync", "QueryAsync" }, methods);
    }
}
