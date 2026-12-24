using ScadaLattice.Adapters.Rest.Events;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Adapters;

public sealed class SearchEventsRequestTests
{
    [Fact]
    public void Empty_request_uses_the_default_page_and_no_filters()
    {
        Assert.Equal(new AuditEventQuery(), new SearchEventsRequest().ToQuery());
    }

    [Fact]
    public void Every_value_is_passed_to_the_matching_filter()
    {
        var request = new SearchEventsRequest
        {
            ProjectId = AuditExamples.IdEndingIn(1).ToString(),
            Category = "SECURITY",
            ActorId = "operator-1",
            InstanceId = AuditExamples.IdEndingIn(2).ToString(),
            From = "2026-10-08T12:00:00Z",
            To = "2026-10-08T13:00:00Z",
            CorrelationId = "req-0001",
            Page = "2",
            PageSize = "20"
        };

        var expected = new AuditEventQuery(
            AuditExamples.IdEndingIn(1), AuditCategory.Security, "operator-1", AuditExamples.IdEndingIn(2),
            AuditExamples.OccurredAt, AuditExamples.OccurredAt.AddHours(1), "req-0001", Page: 2, PageSize: 20);
        Assert.Equal(expected, request.ToQuery());
    }

    [Theory]
    [InlineData("SECURITY", AuditCategory.Security)]
    [InlineData("CONFIGURATION", AuditCategory.Configuration)]
    [InlineData("PROCESS", AuditCategory.Process)]
    public void Category_is_read_from_its_public_name(string text, AuditCategory expected)
    {
        Assert.Equal(expected, new SearchEventsRequest { Category = text }.ToQuery().Category);
    }

    [Theory]
    [InlineData("2026-10-08T12:00:00Z")]
    [InlineData("2026-10-08T12:00:00.000Z")]
    [InlineData("2026-10-08T14:00:00+02:00")]
    [InlineData("2026-10-08T12:00:00")]
    [InlineData("2026-10-08T12:00")]
    public void Equivalent_times_are_read_the_same_and_default_to_utc(string text)
    {
        Assert.Equal(AuditExamples.OccurredAt, new SearchEventsRequest { From = text }.ToQuery().From);
    }

    [Fact]
    public void Date_without_time_is_midnight_utc()
    {
        Assert.Equal(
            new DateTimeOffset(2026, 10, 8, 0, 0, 0, TimeSpan.Zero),
            new SearchEventsRequest { From = "2026-10-08" }.ToQuery().From);
    }

    [Fact]
    public void Largest_page_that_can_be_skipped_to_is_accepted()
    {
        Assert.Equal(int.MaxValue, new SearchEventsRequest { Page = "2147483647", PageSize = "1" }.ToQuery().Page);
    }

    public static TheoryData<SearchEventsRequest> MalformedRequests => new()
    {
        new SearchEventsRequest { ProjectId = "abc" },
        new SearchEventsRequest { InstanceId = "abc" },
        new SearchEventsRequest { Category = "0" },
        new SearchEventsRequest { Category = "security" },
        new SearchEventsRequest { Category = "OTHER" },
        new SearchEventsRequest { From = "yesterday" },
        new SearchEventsRequest { To = "08/10/2026" },
        new SearchEventsRequest { Page = "two" },
        new SearchEventsRequest { PageSize = "1.5" },
        new SearchEventsRequest { PageSize = "99999999999" },
        new SearchEventsRequest { Page = "42949673", PageSize = "100" },
        new SearchEventsRequest { ActorId = "operator\0" },
        new SearchEventsRequest { CorrelationId = "req\n0001" }
    };

    [Theory]
    [MemberData(nameof(MalformedRequests))]
    public void Malformed_value_is_an_invalid_audit_query(SearchEventsRequest request)
    {
        var error = Assert.Throws<InvalidAuditQueryException>(() => request.ToQuery());

        Assert.Equal("AUDIT_QUERY_INVALID", error.Code);
    }
}
