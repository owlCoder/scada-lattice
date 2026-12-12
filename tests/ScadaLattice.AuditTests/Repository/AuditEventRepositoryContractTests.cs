using System.Text.Json.Nodes;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Repository;

public abstract class AuditEventRepositoryContractTests : AuditEventRepositoryContract
{
    [Fact]
    public async Task Append_and_query_round_trip_keeps_every_field()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var original = AuditExamples.Create(
            category: AuditCategory.Configuration,
            action: "alarm_rule.update",
            correlationId: "req-0019",
            actorId: "engineer-1",
            projectId: projectId,
            instanceId: instanceId,
            resourceId: "high-level",
            previousState: "{\"threshold\":85,\"hysteresis\":5}",
            newState: "{\"threshold\":90,\"hysteresis\":5}",
            version: "8");

        await Repository.AppendAsync(original);

        var page = await Repository.QueryAsync(new AuditEventQuery());
        var stored = Assert.Single(page.Items);
        Assert.Equal(original.Id, stored.Id);
        Assert.Equal(original.OccurredAt, stored.OccurredAt);
        Assert.Equal(AuditCategory.Configuration, stored.Category);
        Assert.Equal("alarm_rule.update", stored.Action);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal("req-0019", stored.CorrelationId);
        Assert.Equal("engineer-1", stored.ActorId);
        Assert.Equal(projectId, stored.ProjectId);
        Assert.Equal(instanceId, stored.InstanceId);
        Assert.Equal("high-level", stored.ResourceId);
        Assert.Null(stored.Reason);
        Assert.Equal("8", stored.Version);
        Assert.True(SameJson(original.PreviousState, stored.PreviousState));
        Assert.True(SameJson(original.NewState, stored.NewState));
    }

    [Fact]
    public async Task Append_and_query_round_trip_keeps_an_event_with_only_required_values()
    {
        var original = AuditExamples.Create(
            category: AuditCategory.Security,
            action: "auth.login",
            outcome: AuditOutcome.Denied,
            actorId: null,
            reason: "UNAUTHENTICATED");

        await Repository.AppendAsync(original);

        var stored = Assert.Single((await Repository.QueryAsync(new AuditEventQuery())).Items);
        Assert.Null(stored.ActorId);
        Assert.Null(stored.ProjectId);
        Assert.Null(stored.InstanceId);
        Assert.Null(stored.ResourceId);
        Assert.Null(stored.PreviousState);
        Assert.Null(stored.NewState);
        Assert.Null(stored.Version);
        Assert.Equal(AuditOutcome.Denied, stored.Outcome);
        Assert.Equal("UNAUTHENTICATED", stored.Reason);
    }

    [Fact]
    public async Task Append_rejects_an_id_that_is_already_stored()
    {
        var id = Guid.NewGuid();
        await Repository.AppendAsync(AuditExamples.Create(id: id, action: "command.execute"));

        var exception = await Record.ExceptionAsync(
            () => Repository.AppendAsync(AuditExamples.Create(id: id, action: "alarm.ack")));

        var duplicate = Assert.IsType<DuplicateAuditEventException>(exception);
        Assert.Equal(id, duplicate.EventId);
        var page = await Repository.QueryAsync(new AuditEventQuery());
        var stored = Assert.Single(page.Items);
        Assert.Equal("command.execute", stored.Action);
    }

    [Fact]
    public async Task Query_returns_newest_first_by_default_and_oldest_first_on_request()
    {
        var first = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt);
        var second = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddMinutes(1));
        var third = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddMinutes(2));
        foreach (var auditEvent in new[] { second, third, first })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var newestFirst = await Repository.QueryAsync(new AuditEventQuery());
        var oldestFirst = await Repository.QueryAsync(new AuditEventQuery(NewestFirst: false));

        Assert.Equal(new[] { third.Id, second.Id, first.Id }, newestFirst.Items.Select(item => item.Id).ToList());
        Assert.Equal(new[] { first.Id, second.Id, third.Id }, oldestFirst.Items.Select(item => item.Id).ToList());
    }

    [Fact]
    public async Task Events_with_the_same_time_are_ordered_by_id()
    {
        var low = AuditExamples.Create(id: AuditExamples.IdEndingIn(1));
        var middle = AuditExamples.Create(id: AuditExamples.IdEndingIn(2));
        var high = AuditExamples.Create(id: AuditExamples.IdEndingIn(3));
        foreach (var auditEvent in new[] { middle, high, low })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var newestFirst = await Repository.QueryAsync(new AuditEventQuery());
        var oldestFirst = await Repository.QueryAsync(new AuditEventQuery(NewestFirst: false));

        Assert.Equal(new[] { high.Id, middle.Id, low.Id }, newestFirst.Items.Select(item => item.Id).ToList());
        Assert.Equal(new[] { low.Id, middle.Id, high.Id }, oldestFirst.Items.Select(item => item.Id).ToList());
    }

    [Fact]
    public async Task Searching_by_correlation_id_returns_the_whole_flow_of_one_request_in_order()
    {
        // SC-09 check: one correlation id links a command to its final result.
        var received = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt, action: "command.execute", correlationId: "req-0019");
        var finished = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt.AddSeconds(1), action: "alarm.ack", correlationId: "req-0019");
        var other = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt.AddSeconds(2), action: "command.execute", correlationId: "req-0020");
        foreach (var auditEvent in new[] { finished, other, received })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var page = await Repository.QueryAsync(new AuditEventQuery(CorrelationId: "req-0019", NewestFirst: false));

        Assert.Equal(new[] { received.Id, finished.Id }, page.Items.Select(item => item.Id).ToList());
        Assert.Equal(2, page.TotalCount);
    }

    [Fact]
    public async Task Each_filter_returns_only_matching_events()
    {
        var projectA = Guid.NewGuid();
        var projectB = Guid.NewGuid();
        var instanceA = Guid.NewGuid();
        var instanceB = Guid.NewGuid();
        var a = AuditExamples.Create(
            category: AuditCategory.Process, actorId: "operator-1", projectId: projectA, instanceId: instanceA,
            correlationId: "req-a");
        var b = AuditExamples.Create(
            category: AuditCategory.Configuration, action: "screen.publish", actorId: "engineer-1",
            projectId: projectB, instanceId: instanceB, correlationId: "req-b");
        var c = AuditExamples.Create(
            category: AuditCategory.Security, action: "auth.login", actorId: null, projectId: null,
            instanceId: null, correlationId: "req-c", outcome: AuditOutcome.Denied, reason: "UNAUTHENTICATED");
        foreach (var auditEvent in new[] { a, b, c })
        {
            await Repository.AppendAsync(auditEvent);
        }

        Assert.Equal(new[] { a.Id }, await IdsAsync(new AuditEventQuery(ProjectId: projectA)));
        Assert.Equal(new[] { b.Id }, await IdsAsync(new AuditEventQuery(ProjectId: projectB)));
        Assert.Equal(new[] { c.Id }, await IdsAsync(new AuditEventQuery(Category: AuditCategory.Security)));
        Assert.Equal(new[] { b.Id }, await IdsAsync(new AuditEventQuery(ActorId: "engineer-1")));
        Assert.Equal(new[] { a.Id }, await IdsAsync(new AuditEventQuery(InstanceId: instanceA)));
        Assert.Equal(new[] { c.Id }, await IdsAsync(new AuditEventQuery(CorrelationId: "req-c")));
        Assert.Empty(await IdsAsync(new AuditEventQuery(ActorId: "nobody")));
    }

    [Fact]
    public async Task Filters_are_combined_with_and()
    {
        var projectId = Guid.NewGuid();
        var match = AuditExamples.Create(actorId: "operator-1", projectId: projectId);
        var wrongActor = AuditExamples.Create(actorId: "operator-2", projectId: projectId);
        var wrongProject = AuditExamples.Create(actorId: "operator-1", projectId: Guid.NewGuid());
        foreach (var auditEvent in new[] { match, wrongActor, wrongProject })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var ids = await IdsAsync(new AuditEventQuery(ProjectId: projectId, ActorId: "operator-1"));

        Assert.Equal(new[] { match.Id }, ids);
    }

    [Fact]
    public async Task The_time_range_includes_its_start_and_excludes_its_end()
    {
        var before = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddSeconds(-1));
        var atStart = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt);
        var inside = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddSeconds(30));
        var atEnd = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddMinutes(1));
        foreach (var auditEvent in new[] { before, atStart, inside, atEnd })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var ids = await IdsAsync(new AuditEventQuery(
            From: AuditExamples.OccurredAt, To: AuditExamples.OccurredAt.AddMinutes(1), NewestFirst: false));

        Assert.Equal(new[] { atStart.Id, inside.Id }, ids);
    }

    [Fact]
    public async Task The_time_range_compares_instants_whatever_the_offset_of_the_filter()
    {
        var auditEvent = AuditExamples.Create(occurredAt: AuditExamples.OccurredAt);
        await Repository.AppendAsync(auditEvent);

        var sameInstantInAnotherOffset = AuditExamples.OccurredAt.ToOffset(TimeSpan.FromHours(2));
        var ids = await IdsAsync(new AuditEventQuery(
            From: sameInstantInAnotherOffset, To: sameInstantInAnotherOffset.AddMinutes(1)));

        Assert.Equal(new[] { auditEvent.Id }, ids);
    }

    [Fact]
    public async Task Query_splits_results_into_pages_and_reports_the_total()
    {
        var events = Enumerable.Range(0, 5)
            .Select(index => AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddSeconds(index)))
            .ToList();
        foreach (var auditEvent in events)
        {
            await Repository.AppendAsync(auditEvent);
        }

        var first = await Repository.QueryAsync(new AuditEventQuery(Page: 1, PageSize: 2, NewestFirst: false));
        var second = await Repository.QueryAsync(new AuditEventQuery(Page: 2, PageSize: 2, NewestFirst: false));
        var third = await Repository.QueryAsync(new AuditEventQuery(Page: 3, PageSize: 2, NewestFirst: false));
        var beyond = await Repository.QueryAsync(new AuditEventQuery(Page: 4, PageSize: 2, NewestFirst: false));

        Assert.Equal(new[] { events[0].Id, events[1].Id }, first.Items.Select(item => item.Id).ToList());
        Assert.Equal(new[] { events[2].Id, events[3].Id }, second.Items.Select(item => item.Id).ToList());
        Assert.Equal(new[] { events[4].Id }, third.Items.Select(item => item.Id).ToList());
        Assert.Empty(beyond.Items);
        Assert.All(new[] { first, second, third, beyond }, page => Assert.Equal(5, page.TotalCount));
        Assert.Equal(2, second.Page);
        Assert.Equal(2, second.PageSize);
    }

    [Fact]
    public async Task Query_with_no_match_returns_an_empty_page()
    {
        await Repository.AppendAsync(AuditExamples.Create());

        var page = await Repository.QueryAsync(new AuditEventQuery(CorrelationId: "req-missing"));

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Fact]
    public async Task Query_rejects_a_query_that_cannot_be_used()
    {
        var exception = await Record.ExceptionAsync(() => Repository.QueryAsync(new AuditEventQuery(Page: 0)));

        Assert.IsType<InvalidAuditQueryException>(exception);
    }

    [Fact]
    public async Task Concurrent_appends_are_all_stored()
    {
        var events = Enumerable.Range(0, 50)
            .Select(index => AuditExamples.Create(occurredAt: AuditExamples.OccurredAt.AddSeconds(index)))
            .ToList();

        await Task.WhenAll(events.Select(auditEvent => Repository.AppendAsync(auditEvent)));

        var page = await Repository.QueryAsync(new AuditEventQuery(PageSize: AuditEventQuery.MaxPageSize));
        Assert.Equal(50, page.TotalCount);
        Assert.Equal(50, page.Items.Select(item => item.Id).Distinct().Count());
    }

    [Fact]
    public async Task A_masked_state_is_stored_and_returned_without_the_secret()
    {
        var auditEvent = AuditExamples.Create(
            category: AuditCategory.Security,
            action: "user.role.assign",
            actorId: "admin-1",
            resourceId: "operator-2",
            previousState: "{\"role\":\"viewer\",\"token\":\"hunter2\"}",
            newState: "{\"role\":\"operator\",\"token\":\"hunter2\"}");

        await Repository.AppendAsync(auditEvent);

        var stored = Assert.Single((await Repository.QueryAsync(new AuditEventQuery())).Items);
        Assert.True(SameJson("{\"role\":\"viewer\",\"token\":\"***\"}", stored.PreviousState));
        Assert.True(SameJson("{\"role\":\"operator\",\"token\":\"***\"}", stored.NewState));
        Assert.DoesNotContain("hunter2", stored.PreviousState);
        Assert.DoesNotContain("hunter2", stored.NewState);
    }

    [Fact]
    public async Task A_succeeded_command_leaves_a_record_with_its_state_change()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var command = AuditExamples.Create(
            action: "command.execute",
            outcome: AuditOutcome.Succeeded,
            correlationId: "req-0018",
            actorId: "operator-1",
            projectId: projectId,
            instanceId: instanceId,
            resourceId: "set_pump",
            previousState: "{\"pump_enabled\":false}",
            newState: "{\"pump_enabled\":true}");

        await Repository.AppendAsync(command);

        var stored = Assert.Single((await Repository.QueryAsync(new AuditEventQuery(InstanceId: instanceId))).Items);
        Assert.Equal(AuditCategory.Process, stored.Category);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Null(stored.Reason);
        Assert.Equal("operator-1", stored.ActorId);
        Assert.Equal(projectId, stored.ProjectId);
        Assert.Equal("set_pump", stored.ResourceId);
        Assert.True(SameJson("{\"pump_enabled\":false}", stored.PreviousState));
        Assert.True(SameJson("{\"pump_enabled\":true}", stored.NewState));
    }

    [Fact]
    public async Task A_denied_command_leaves_a_record_with_actor_and_reason_but_no_state_change()
    {
        // SC-S1 and AT-SC-04: a viewer tries to switch the pump on and gets 403.
        var instanceId = Guid.NewGuid();
        var denied = AuditExamples.Create(
            action: "command.execute",
            outcome: AuditOutcome.Denied,
            correlationId: "req-0019",
            actorId: "viewer-1",
            instanceId: instanceId,
            resourceId: "set_pump",
            reason: "FORBIDDEN");

        await Repository.AppendAsync(denied);

        var stored = Assert.Single((await Repository.QueryAsync(new AuditEventQuery(ActorId: "viewer-1"))).Items);
        Assert.Equal(AuditCategory.Process, stored.Category);
        Assert.Equal(AuditOutcome.Denied, stored.Outcome);
        Assert.Equal("FORBIDDEN", stored.Reason);
        Assert.Equal(instanceId, stored.InstanceId);
        Assert.Equal("req-0019", stored.CorrelationId);
        Assert.Null(stored.PreviousState);
        Assert.Null(stored.NewState);
    }

    [Fact]
    public async Task Searching_by_correlation_id_links_a_command_to_its_final_result()
    {
        var instanceId = Guid.NewGuid();
        var deniedAttempt = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt,
            action: "command.execute",
            outcome: AuditOutcome.Denied,
            correlationId: "req-0020",
            actorId: "viewer-1",
            instanceId: instanceId,
            resourceId: "stop",
            reason: "FORBIDDEN");
        var command = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt.AddSeconds(5),
            action: "command.execute",
            correlationId: "req-0021",
            actorId: "operator-1",
            instanceId: instanceId,
            resourceId: "stop");
        var result = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt.AddSeconds(6),
            action: "instance.stop",
            correlationId: "req-0021",
            actorId: "operator-1",
            instanceId: instanceId,
            previousState: "\"RUNNING\"",
            newState: "\"STOPPED\"");
        var later = AuditExamples.Create(
            occurredAt: AuditExamples.OccurredAt.AddSeconds(7),
            action: "instance.reset",
            correlationId: "req-0022",
            actorId: "operator-1",
            instanceId: instanceId);
        foreach (var auditEvent in new[] { result, later, deniedAttempt, command })
        {
            await Repository.AppendAsync(auditEvent);
        }

        var flow = await Repository.QueryAsync(new AuditEventQuery(CorrelationId: "req-0021", NewestFirst: false));
        var deniedFlow = await Repository.QueryAsync(new AuditEventQuery(CorrelationId: "req-0020"));

        Assert.Equal(new[] { command.Id, result.Id }, flow.Items.Select(item => item.Id).ToList());
        Assert.All(flow.Items, item => Assert.Equal(AuditOutcome.Succeeded, item.Outcome));
        Assert.True(SameJson("\"STOPPED\"", flow.Items[^1].NewState));
        var denied = Assert.Single(deniedFlow.Items);
        Assert.Equal(AuditOutcome.Denied, denied.Outcome);
        Assert.Equal("FORBIDDEN", denied.Reason);
    }

    private async Task<List<Guid>> IdsAsync(AuditEventQuery query) =>
        (await Repository.QueryAsync(query)).Items.Select(item => item.Id).ToList();

    // PostgreSQL jsonb may reorder keys and drop spaces, so JSON is compared by meaning, not by text.
    private static bool SameJson(string? expected, string? actual) =>
        expected is null || actual is null
            ? expected is null && actual is null
            : JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual));
}
