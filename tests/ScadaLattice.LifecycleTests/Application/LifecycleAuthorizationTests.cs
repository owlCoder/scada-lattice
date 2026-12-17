using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Application;

public sealed class LifecycleAuthorizationTests
{
    private const string UserId = "operator-1";

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _instanceId = Guid.NewGuid();
    private readonly CorrelationStub _correlation = new() { CorrelationId = "req-0019" };
    private readonly FixedTimeProvider _time = new();
    private readonly AuthorizationStub _authorization = new();
    private readonly AuditStub _audit = new();
    private readonly InstanceStoreFake _store = new();
    private readonly RuntimeFake _runtime = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task MissingIdentity_IsRejectedAsUnauthenticated(string? userId)
    {
        var handler = CreateHandler(userId);

        await Assert.ThrowsAsync<UnauthenticatedException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Start));

        Assert.Empty(_authorization.Calls);
        var audit = Assert.Single(_audit.Events);
        Assert.Null(audit.ActorId);
        Assert.Equal(LifecycleAuditOutcomes.Denied, audit.Outcome);
        Assert.Equal(UnauthenticatedException.ErrorCode, audit.Reason);
        AssertNoInstanceWork();
    }

    [Fact]
    public async Task NonMember_IsAnsweredAsNotFound_SoTheProjectIsNotDisclosed()
    {
        _authorization.Access = LifecycleAccess.NotMember;
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Pause));

        var audit = Assert.Single(_audit.Events);
        Assert.Equal(UserId, audit.ActorId);
        Assert.Equal(LifecycleAuditOutcomes.Denied, audit.Outcome);
        Assert.Equal(ForbiddenException.ErrorCode, audit.Reason);
        Assert.Equal(LifecycleAuditActions.Pause, audit.Action);
        AssertNoInstanceWork();
    }

    [Fact]
    public async Task MemberWithoutPermission_IsForbidden()
    {
        _authorization.Access = LifecycleAccess.Forbidden;
        var handler = CreateHandler("viewer-1");

        await Assert.ThrowsAsync<ForbiddenException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Start));

        var audit = Assert.Single(_audit.Events);
        Assert.Equal("viewer-1", audit.ActorId);
        Assert.Equal(LifecycleAuditOutcomes.Denied, audit.Outcome);
        Assert.Equal(ForbiddenException.ErrorCode, audit.Reason);
        AssertNoInstanceWork();
    }

    [Fact]
    public async Task DeniedAudit_CarriesRequestContext()
    {
        _authorization.Access = LifecycleAccess.Forbidden;
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Reset));

        var audit = Assert.Single(_audit.Events);
        Assert.NotEqual(Guid.Empty, audit.EventId);
        Assert.Equal(_time.Now, audit.OccurredAt);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
        Assert.Equal(_projectId, audit.ProjectId);
        Assert.Equal(_instanceId, audit.InstanceId);
        Assert.Equal(LifecycleAuditActions.Reset, audit.Action);
        Assert.Equal("req-0019", audit.CorrelationId);
        Assert.Null(audit.PreviousState);
        Assert.Null(audit.NewState);
    }

    [Fact]
    public async Task Authorization_IsCheckedForTheCallerAndTheRequestedProject()
    {
        _authorization.Access = LifecycleAccess.Forbidden;
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Stop));

        var call = Assert.Single(_authorization.Calls);
        Assert.Equal(UserId, call.UserId);
        Assert.Equal(_projectId, call.ProjectId);
    }

    [Fact]
    public async Task AuthorizationFailure_PropagatesWithoutAuditOrInstanceWork()
    {
        var failure = new DependencyUnavailableException();
        _authorization.Failure = failure;
        var handler = CreateHandler(UserId);

        var thrown = await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Start));

        Assert.Same(failure, thrown);
        Assert.Empty(_audit.Events);
        AssertNoInstanceWork();
    }

    [Fact]
    public async Task AuditFailure_OnDenial_IsNotSwallowed()
    {
        _authorization.Access = LifecycleAccess.Forbidden;
        _audit.Failure = new InvalidOperationException("Audit store unavailable.");
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(Command(), LifecycleOperation.Start));
    }

    [Fact]
    public async Task AllowedCaller_PassesTheGateWithoutADenial()
    {
        _store.Seed(SimulatorInstance.CreateReady(
            _instanceId, _projectId, "tank-model", "tank-01", new Dictionary<string, double>()));
        var handler = CreateHandler(UserId);

        var result = await handler.HandleAsync(Command(), LifecycleOperation.Start);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Single(_authorization.Calls);
        Assert.DoesNotContain(_audit.Events, e => e.Outcome == LifecycleAuditOutcomes.Denied);
    }

    [Fact]
    public async Task UnknownOperation_IsRejectedBeforeAnyCheck()
    {
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => handler.HandleAsync(Command(), (LifecycleOperation)999));

        Assert.Empty(_authorization.Calls);
        Assert.Empty(_audit.Events);
    }

    [Fact]
    public async Task NullCommand_IsRejected()
    {
        var handler = CreateHandler(UserId);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => handler.HandleAsync(null!, LifecycleOperation.Start));
    }

    [Fact]
    public void Constructor_RejectsMissingDependencies()
    {
        var user = new CurrentUserStub(UserId);

        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(null!, _correlation, _authorization, _audit, _store, _runtime, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, null!, _authorization, _audit, _store, _runtime, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, _correlation, null!, _audit, _store, _runtime, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, _correlation, _authorization, null!, _store, _runtime, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, _correlation, _authorization, _audit, null!, _runtime, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, _correlation, _authorization, _audit, _store, null!, _time));
        Assert.Throws<ArgumentNullException>(() => new LifecycleHandler(user, _correlation, _authorization, _audit, _store, _runtime, null!));
    }

    private LifecycleHandler CreateHandler(string? userId) =>
        new(new CurrentUserStub(userId), _correlation, _authorization, _audit, _store, _runtime, _time);

    private LifecycleCommand Command(int expectedStateVersion = 1) =>
        new(_projectId, _instanceId, expectedStateVersion);

    private void AssertNoInstanceWork()
    {
        Assert.Equal(0, _store.GetCalls);
        Assert.Equal(0, _store.UpdateCalls);
        Assert.Equal(0, _runtime.ExclusiveCalls);
        Assert.Empty(_runtime.Applied);
    }
}
