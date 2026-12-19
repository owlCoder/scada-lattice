using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulatorRegistry;

namespace ScadaLattice.SimulatorTests.Audit;

public class SimulatorAuditTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly DevelopmentSimulatorAudit _port = new();
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _instanceId = Guid.NewGuid();

    [Fact]
    public async Task SuccessfulRegistration_IsRecordedOnce_WithTheNewInstance()
    {
        var audit = Create(user: "alice");

        var result = await audit.RunAsync(
            SimulatorAuditActions.Register, _projectId, instanceId: null, _ => Task.FromResult(_instanceId), created => created);

        Assert.Equal(_instanceId, result);
        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("simulator.instance.register", written.Action);
        Assert.Equal("SUCCEEDED", written.Outcome);
        Assert.Null(written.Reason);
        Assert.Equal("alice", written.ActorId);
        Assert.Equal(_projectId, written.ProjectId);
        Assert.Equal(_instanceId, written.InstanceId);
        Assert.Equal(_instanceId.ToString("D"), written.ResourceId);
        Assert.Equal("req-1", written.CorrelationId);
        Assert.Equal(Now, written.OccurredAt);
        Assert.NotEqual(Guid.Empty, written.EventId);
    }

    [Fact]
    public async Task RejectedRegistration_IsRecordedAsFailed_WithTheErrorCode_AndThrownAgain()
    {
        var audit = Create(user: "alice");
        var rejection = new DuplicateInstanceNameException(_projectId);

        var thrown = await Assert.ThrowsAsync<DuplicateInstanceNameException>(
            () => audit.RunAsync<int>(SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw rejection));

        Assert.Same(rejection, thrown);
        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("FAILED", written.Outcome);
        Assert.Equal(rejection.Code, written.Reason);
        Assert.NotEqual(rejection.Message, written.Reason);
        Assert.Equal("alice", written.ActorId);
        Assert.Null(written.InstanceId);
        Assert.Null(written.ResourceId);
    }

    [Fact]
    public async Task RemovalFromAProjectTheCallerCannotSee_IsRecordedAsFailed_WithTheRequestedInstance()
    {
        var audit = Create(user: "bob");
        var rejection = new ProjectNotFoundException(_projectId);

        await Assert.ThrowsAsync<ProjectNotFoundException>(
            () => audit.RunAsync<int>(SimulatorAuditActions.Remove, _projectId, _instanceId, _ => throw rejection));

        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("simulator.instance.remove", written.Action);
        Assert.Equal("FAILED", written.Outcome);
        Assert.Equal(rejection.Code, written.Reason);
        Assert.Equal(_instanceId, written.InstanceId);
    }

    [Fact]
    public async Task CallerWithoutIdentity_IsRecordedAsDenied_WithoutAnActor()
    {
        var audit = Create(user: " ");

        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => audit.RunAsync<int>(
                SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new UnauthenticatedException()));

        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("DENIED", written.Outcome);
        Assert.Equal("UNAUTHENTICATED", written.Reason);
        Assert.Null(written.ActorId);
    }

    [Fact]
    public async Task CallerWithoutPermission_IsRecordedAsDenied()
    {
        var audit = Create(user: "bob");

        await Assert.ThrowsAsync<ForbiddenException>(
            () => audit.RunAsync<int>(SimulatorAuditActions.Remove, _projectId, _instanceId, _ => throw new ForbiddenException()));

        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("DENIED", written.Outcome);
        Assert.Equal("FORBIDDEN", written.Reason);
        Assert.Equal("bob", written.ActorId);
    }

    [Fact]
    public async Task UnavailableDependency_IsRecordedAsFailed()
    {
        var audit = Create(user: "alice");

        await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => audit.RunAsync<int>(
                SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new DependencyUnavailableException()));

        var written = Assert.Single(_port.ReadEvents());
        Assert.Equal("FAILED", written.Outcome);
        Assert.Equal("DEPENDENCY_UNAVAILABLE", written.Reason);
    }

    [Fact]
    public async Task UnexpectedFailure_IsNotRecorded_AndIsThrownAgain()
    {
        var audit = Create(user: "alice");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => audit.RunAsync<int>(
                SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new InvalidOperationException("boom")));

        Assert.Empty(_port.ReadEvents());
    }

    [Fact]
    public async Task EmptyIds_AreRecordedAsNull()
    {
        var audit = Create(user: "alice");

        await audit.RunAsync(SimulatorAuditActions.Remove, Guid.Empty, Guid.Empty, _ => Task.FromResult(0));

        var written = Assert.Single(_port.ReadEvents());
        Assert.Null(written.ProjectId);
        Assert.Null(written.InstanceId);
        Assert.Null(written.ResourceId);
    }

    /// <summary>
    /// The SC-09 audit model rejects a broken event with InvalidAuditEventException. Every kind of event this
    /// module writes is passed through the same factory the SC-09 adapter uses.
    /// </summary>
    [Fact]
    public async Task EveryKindOfEvent_IsAcceptedByTheAuditModel()
    {
        var audit = Create(user: "alice");
        var anonymous = Create(user: null);
        await audit.RunAsync(
            SimulatorAuditActions.Register, _projectId, instanceId: null, _ => Task.FromResult(_instanceId), created => created);
        await audit.RunAsync(SimulatorAuditActions.Remove, _projectId, _instanceId, _ => Task.FromResult(0));
        await Record.ExceptionAsync(() => audit.RunAsync<int>(
            SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new DuplicateInstanceNameException(_projectId)));
        await Record.ExceptionAsync(() => audit.RunAsync<int>(
            SimulatorAuditActions.Remove, _projectId, _instanceId, _ => throw new SimulatorInstanceNotFoundException(_instanceId)));
        await Record.ExceptionAsync(() => audit.RunAsync<int>(
            SimulatorAuditActions.Remove, Guid.Empty, Guid.Empty, _ => throw new ProjectNotFoundException(Guid.Empty)));
        await Record.ExceptionAsync(() => audit.RunAsync<int>(
            SimulatorAuditActions.Remove, _projectId, _instanceId, _ => throw new ForbiddenException()));
        await Record.ExceptionAsync(() => audit.RunAsync<int>(
            SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new DependencyUnavailableException()));
        await Record.ExceptionAsync(() => anonymous.RunAsync<int>(
            SimulatorAuditActions.Register, _projectId, instanceId: null, _ => throw new UnauthenticatedException()));

        var events = _port.ReadEvents();

        Assert.Equal(8, events.Count);
        Assert.All(events, written =>
        {
            var stored = AuditEvent.Create(
                id: written.EventId,
                occurredAt: written.OccurredAt,
                category: AuditCategory.Configuration,
                action: written.Action,
                outcome: written.Outcome switch
                {
                    "SUCCEEDED" => AuditOutcome.Succeeded,
                    "DENIED" => AuditOutcome.Denied,
                    "FAILED" => AuditOutcome.Failed,
                    _ => throw new InvalidAuditEventException("Outcome must be SUCCEEDED, DENIED or FAILED.")
                },
                correlationId: written.CorrelationId,
                actorId: written.ActorId,
                projectId: written.ProjectId,
                instanceId: written.InstanceId,
                resourceId: written.ResourceId,
                reason: written.Reason);
            Assert.Equal(written.Reason, stored.Reason);
        });
    }

    [Fact]
    public void InMemoryPort_IsOnlyAStandIn_AndNeverReplacesARegisteredAdapter()
    {
        var adapter = new DevelopmentSimulatorAudit();
        var withAdapter = new ServiceCollection();
        withAdapter.AddSingleton<ISimulatorAuditPort>(adapter);
        withAdapter.AddInMemorySimulatorRegistry();
        var withoutAdapter = new ServiceCollection();
        withoutAdapter.AddInMemorySimulatorRegistry();

        Assert.Same(adapter, withAdapter.Single(service => service.ServiceType == typeof(ISimulatorAuditPort)).ImplementationInstance);
        Assert.Equal(
            typeof(DevelopmentSimulatorAudit),
            withoutAdapter.Single(service => service.ServiceType == typeof(ISimulatorAuditPort)).ImplementationType);
    }

    private SimulatorAudit Create(string? user) =>
        new(_port, new FixedUser(user), new FixedCorrelation(), new FixedTime());

    private sealed class FixedUser(string? userId) : ICurrentUser
    {
        public string? UserId { get; } = userId;
    }

    private sealed class FixedCorrelation : ICorrelationContext
    {
        public string CorrelationId => "req-1";
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}