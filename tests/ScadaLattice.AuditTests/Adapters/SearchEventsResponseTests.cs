using System.Text.Json;
using ScadaLattice.Adapters.Rest.Events;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Adapters;

public sealed class SearchEventsResponseTests
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public void Json_has_the_shape_the_events_page_expects()
    {
        // Same names as frontend/src/events/types.ts.
        var denied = AuditExamples.Create(
            id: AuditExamples.IdEndingIn(1),
            category: AuditCategory.Configuration,
            action: "screen.save",
            outcome: AuditOutcome.Denied,
            projectId: AuditExamples.IdEndingIn(2),
            instanceId: AuditExamples.IdEndingIn(3),
            resourceId: "screen-1",
            reason: "FORBIDDEN",
            previousState: "{\"name\":\"A\"}",
            newState: "{\"name\":\"B\"}",
            version: "7");

        var json = JsonSerializer.SerializeToElement(
            SearchEventsResponse.From(new AuditEventPage(new[] { denied }, 41, 3, 20)), WebJson);

        Assert.Equal(
            new[] { "items", "totalCount", "page", "pageSize" },
            json.EnumerateObject().Select(property => property.Name));
        Assert.Equal(41, json.GetProperty("totalCount").GetInt32());
        Assert.Equal(3, json.GetProperty("page").GetInt32());
        Assert.Equal(20, json.GetProperty("pageSize").GetInt32());

        var item = Assert.Single(json.GetProperty("items").EnumerateArray());
        var expected = new Dictionary<string, string?>
        {
            ["eventId"] = "00000000-0000-0000-0000-000000000001",
            ["occurredAt"] = "2026-10-08T12:00:00+00:00",
            ["category"] = "CONFIGURATION",
            ["action"] = "screen.save",
            ["outcome"] = "DENIED",
            ["reason"] = "FORBIDDEN",
            ["correlationId"] = "req-0001",
            ["actorId"] = "operator-1",
            ["projectId"] = "00000000-0000-0000-0000-000000000002",
            ["instanceId"] = "00000000-0000-0000-0000-000000000003",
            ["resourceId"] = "screen-1",
            ["previousState"] = "{\"name\":\"A\"}",
            ["newState"] = "{\"name\":\"B\"}",
            ["version"] = "7"
        };
        Assert.Equal(expected, item.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()));
    }

    [Theory]
    [InlineData(AuditCategory.Security, AuditOutcome.Succeeded, "SECURITY", "SUCCEEDED")]
    [InlineData(AuditCategory.Configuration, AuditOutcome.Denied, "CONFIGURATION", "DENIED")]
    [InlineData(AuditCategory.Process, AuditOutcome.Failed, "PROCESS", "FAILED")]
    public void Category_and_outcome_are_uppercase(
        AuditCategory category, AuditOutcome outcome, string categoryText, string outcomeText)
    {
        var response = EventResponse.From(AuditExamples.Create(
            category: category,
            outcome: outcome,
            reason: outcome == AuditOutcome.Succeeded ? null : "SOME_REASON"));

        Assert.Equal(categoryText, response.Category);
        Assert.Equal(outcomeText, response.Outcome);
    }
}
