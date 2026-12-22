using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.LifecycleTests.Application;

namespace ScadaLattice.LifecycleTests.Development;

public sealed class DevelopmentLifecyclePortsTests
{
    [Fact]
    public async Task Authorization_AllowsEveryCaller_AndRecordsTheCall()
    {
        var port = new DevelopmentLifecycleAuthorizationPort();
        var projectId = Guid.NewGuid();

        var access = await port.CheckAsync("viewer-1", projectId);

        Assert.Equal(LifecycleAccess.Allowed, access);
        var call = Assert.Single(port.Calls);
        Assert.Equal("viewer-1", call.UserId);
        Assert.Equal(projectId, call.ProjectId);
    }

    [Fact]
    public async Task Authorization_HonoursCancellation_WithoutRecording()
    {
        var port = new DevelopmentLifecycleAuthorizationPort();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => port.CheckAsync("operator-1", Guid.NewGuid(), cancelled.Token));

        Assert.Empty(port.Calls);
    }

    [Fact]
    public async Task Audit_KeepsEventsInOrder()
    {
        var port = new DevelopmentLifecycleAuditPort();
        var first = Event(LifecycleAuditActions.Start);
        var second = Event(LifecycleAuditActions.Stop);

        await port.WriteAsync(first);
        await port.WriteAsync(second);

        Assert.Equal(new[] { first, second }, port.Events);
    }

    [Fact]
    public async Task Audit_RejectsNullEvent()
    {
        var port = new DevelopmentLifecycleAuditPort();

        await Assert.ThrowsAsync<ArgumentNullException>(() => port.WriteAsync(null!));
        Assert.Empty(port.Events);
    }

    [Fact]
    public async Task Audit_HonoursCancellation_WithoutStoring()
    {
        var port = new DevelopmentLifecycleAuditPort();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => port.WriteAsync(Event(LifecycleAuditActions.Start), cancelled.Token));

        Assert.Empty(port.Events);
    }

    [Fact]
    public async Task Handler_WithDevelopmentPorts_StartsInstance_AndAuditsSuccess()
    {
        var projectId = Guid.NewGuid();
        var authorization = new DevelopmentLifecycleAuthorizationPort();
        var audit = new DevelopmentLifecycleAuditPort();
        var store = new InstanceStoreFake();
        var ready = SimulatorInstance.CreateReady(
            Guid.NewGuid(), projectId, "tank-model", "tank-01", new Dictionary<string, double>());
        store.Seed(ready);

        var handler = new LifecycleHandler(
            new CurrentUserStub("operator-1"),
            new CorrelationStub(),
            authorization,
            audit,
            store,
            new RuntimeFake(),
            new FixedTimeProvider());

        var result = await handler.HandleAsync(
            new LifecycleCommand(projectId, ready.Id, 1), LifecycleOperation.Start);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(
            new DevelopmentLifecycleAuthorizationPort.AuthorizationCall("operator-1", projectId),
            Assert.Single(authorization.Calls));
        var auditEvent = Assert.Single(audit.Events);
        Assert.Equal(LifecycleAuditActions.Start, auditEvent.Action);
        Assert.Equal(LifecycleAuditOutcomes.Succeeded, auditEvent.Outcome);
    }

    private static LifecycleAuditEvent Event(string action) => new(
        EventId: Guid.NewGuid(),
        OccurredAt: new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero),
        ActorId: "operator-1",
        ProjectId: Guid.NewGuid(),
        InstanceId: Guid.NewGuid(),
        Action: action,
        Outcome: LifecycleAuditOutcomes.Succeeded,
        Reason: null,
        CorrelationId: "development-correlation");
}
