using System.Text.RegularExpressions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Application;

/// <summary>
/// Verifies the audit trail of lifecycle requests (specification 9.2, 9.4, SC-S1): exactly one event per
/// request, with identity, UTC time, correlation id, outcome and reason, and no secrets.
/// </summary>
public sealed class LifecycleAuditTests
{
    private const string UserId = "operator-1";
    private const string CorrelationId = "req-0019";

    // Rules of the SC-09 audit model (AuditEvent.Create), checked here so the SC-09 adapter can map
    // every lifecycle event without rejecting it.
    private static readonly Regex Sc9Action = new(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$");
    private static readonly Regex Sc9Reason = new(@"^[A-Z][A-Z0-9_]*$");

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly FixedTimeProvider _time = new();
    private readonly AuthorizationStub _authorization = new();
    private readonly AuditStub _audit = new();
    private readonly InstanceStoreFake _store = new();
    private readonly RuntimeFake _runtime = new();

    public static TheoryData<LifecycleOperation, int, string, string> SuccessfulOperations => new()
    {
        { LifecycleOperation.Start, 1, "READY", "RUNNING" },
        { LifecycleOperation.Pause, 2, "RUNNING", "PAUSED" },
        { LifecycleOperation.Resume, 3, "PAUSED", "RUNNING" },
        { LifecycleOperation.Stop, 2, "RUNNING", "STOPPED" },
        { LifecycleOperation.Reset, 3, "PAUSED", "READY" }
    };

    [Theory]
    [MemberData(nameof(SuccessfulOperations))]
    public async Task SuccessfulOperation_IsAuditedOnceWithFullContext(
        LifecycleOperation operation,
        int expectedVersion,
        string previousState,
        string newState)
    {
        var instance = Seed(InState(previousState));

        await Handler(UserId).HandleAsync(Command(instance, expectedVersion), operation);

        var audit = Assert.Single(_audit.Events);
        Assert.NotEqual(Guid.Empty, audit.EventId);
        Assert.Equal(_time.Now, audit.OccurredAt);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
        Assert.Equal(UserId, audit.ActorId);
        Assert.Equal(_projectId, audit.ProjectId);
        Assert.Equal(instance.Id, audit.InstanceId);
        Assert.Equal(LifecycleAuditActions.For(operation), audit.Action);
        Assert.Equal(LifecycleAuditOutcomes.Succeeded, audit.Outcome);
        Assert.Null(audit.Reason);
        Assert.Equal(CorrelationId, audit.CorrelationId);
        Assert.Equal(previousState, audit.PreviousState);
        Assert.Equal(newState, audit.NewState);
        Assert.Equal(expectedVersion, audit.PreviousStateVersion);
        Assert.Equal(expectedVersion + 1, audit.NewStateVersion);
        AssertCompatibleWithSc9(audit);
    }

    [Theory]
    [InlineData("unauthenticated", "DENIED", "UNAUTHENTICATED")]
    [InlineData("not-member", "DENIED", "FORBIDDEN")]
    [InlineData("forbidden", "DENIED", "FORBIDDEN")]
    [InlineData("missing-instance", "FAILED", "INSTANCE_NOT_FOUND")]
    [InlineData("disallowed-transition", "FAILED", "STATE_CONFLICT")]
    [InlineData("stale-version", "FAILED", "STATE_VERSION_CONFLICT")]
    [InlineData("runtime-unavailable", "FAILED", "DEPENDENCY_UNAVAILABLE")]
    [InlineData("runtime-error", "FAILED", "INTERNAL_ERROR")]
    public async Task UnsuccessfulRequest_IsAuditedOnceWithOutcomeAndReason(
        string scenario,
        string outcome,
        string reason)
    {
        await Assert.ThrowsAnyAsync<Exception>(() => RunScenarioAsync(scenario));

        var audit = Assert.Single(_audit.Events);
        Assert.Equal(outcome, audit.Outcome);
        Assert.Equal(reason, audit.Reason);
        Assert.Equal(CorrelationId, audit.CorrelationId);
        Assert.Equal(_time.Now, audit.OccurredAt);
        Assert.Null(audit.NewState);
        Assert.Null(audit.NewStateVersion);
        AssertCompatibleWithSc9(audit);
    }

    [Fact]
    public async Task UnauthenticatedAttempt_HasNoActor()
    {
        await Assert.ThrowsAsync<UnauthenticatedException>(() => RunScenarioAsync("unauthenticated"));

        Assert.Null(Assert.Single(_audit.Events).ActorId);
    }

    [Fact]
    public async Task EachRequest_GetsItsOwnEventId()
    {
        var instance = Seed(InState("READY"));
        var handler = Handler(UserId);

        await handler.HandleAsync(Command(instance, 1), LifecycleOperation.Start);
        await handler.HandleAsync(Command(instance, 2), LifecycleOperation.Pause);
        _authorization.Access = LifecycleAccess.Forbidden;
        await Assert.ThrowsAsync<ForbiddenException>(
            () => handler.HandleAsync(Command(instance, 3), LifecycleOperation.Resume));

        var ids = _audit.Events.Select(e => e.EventId).ToList();
        Assert.Equal(3, ids.Count);
        Assert.Equal(3, ids.Distinct().Count());
    }

    [Fact]
    public async Task FailureDetails_NeverReachTheAuditEvent()
    {
        var instance = Seed(InState("READY"));
        _runtime.ApplyFailure = new InvalidOperationException(
            "Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.secret password=hunter2 at C:\\srv\\runtime");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler(UserId).HandleAsync(Command(instance, 1), LifecycleOperation.Start));

        var audit = Assert.Single(_audit.Events);
        foreach (var value in TextFields(audit))
        {
            Assert.DoesNotContain("Bearer", value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("password", value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hunter2", value, StringComparison.Ordinal);
            Assert.DoesNotContain("C:\\", value, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Audit_IsNotCancelledByTheRequestToken()
    {
        var instance = Seed(InState("READY"));
        using var request = new CancellationTokenSource();

        await Handler(UserId).HandleAsync(Command(instance, 1), LifecycleOperation.Start, request.Token);

        Assert.Single(_audit.Events);
        Assert.False(_audit.ReceivedCancellableToken);
    }

    [Fact]
    public async Task AuditFailureAfterSuccess_IsReported_AndTheStateChangeRemains()
    {
        // Current policy until agreed with SC-09: the failure is not hidden. The state change has already
        // been stored and activated, so it is not reported as if it never happened.
        var instance = Seed(InState("READY"));
        _audit.Failure = new InvalidOperationException("Audit store unavailable.");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Handler(UserId).HandleAsync(Command(instance, 1), LifecycleOperation.Start));

        var stored = _store.Stored(instance.Id)!;
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
        Assert.Single(_runtime.Applied);
    }

    private async Task RunScenarioAsync(string scenario)
    {
        var instance = Seed(InState("READY"));
        var userId = UserId;
        var operation = LifecycleOperation.Start;
        var command = Command(instance, 1);

        switch (scenario)
        {
            case "unauthenticated":
                userId = null!;
                break;
            case "not-member":
                _authorization.Access = LifecycleAccess.NotMember;
                break;
            case "forbidden":
                _authorization.Access = LifecycleAccess.Forbidden;
                break;
            case "missing-instance":
                command = new LifecycleCommand(_projectId, Guid.NewGuid(), 1);
                break;
            case "disallowed-transition":
                operation = LifecycleOperation.Pause;
                break;
            case "stale-version":
                command = Command(instance, 7);
                break;
            case "runtime-unavailable":
                _runtime.ApplyFailure = new DependencyUnavailableException();
                break;
            case "runtime-error":
                _runtime.ApplyFailure = new InvalidOperationException("Unexpected runtime failure.");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario), scenario, null);
        }

        await Handler(userId).HandleAsync(command, operation);
    }

    private static void AssertCompatibleWithSc9(LifecycleAuditEvent audit)
    {
        Assert.Matches(Sc9Action, audit.Action);
        Assert.True(audit.Action.Length <= 64);
        Assert.Contains(audit.Outcome, new[]
        {
            LifecycleAuditOutcomes.Succeeded, LifecycleAuditOutcomes.Denied, LifecycleAuditOutcomes.Failed
        });

        if (audit.Outcome == LifecycleAuditOutcomes.Succeeded)
        {
            Assert.Null(audit.Reason);
        }
        else
        {
            Assert.NotNull(audit.Reason);
            Assert.Matches(Sc9Reason, audit.Reason);
        }

        Assert.NotEqual(Guid.Empty, audit.ProjectId);
        Assert.NotEqual(Guid.Empty, audit.InstanceId);
        Assert.False(string.IsNullOrWhiteSpace(audit.CorrelationId));
    }

    private static IEnumerable<string> TextFields(LifecycleAuditEvent audit) =>
        new[] { audit.ActorId, audit.Action, audit.Outcome, audit.Reason, audit.CorrelationId, audit.PreviousState, audit.NewState }
            .Where(value => value is not null)
            .Select(value => value!);

    private LifecycleHandler Handler(string? userId) =>
        new(new CurrentUserStub(userId), new CorrelationStub { CorrelationId = CorrelationId },
            _authorization, _audit, _store, _runtime, _time);

    private SimulatorInstance Seed(SimulatorInstance instance)
    {
        _store.Seed(instance);
        return instance;
    }

    private SimulatorInstance InState(string state)
    {
        var ready = SimulatorInstance.CreateReady(
            Guid.NewGuid(), _projectId, "tank-model", "tank-01",
            new Dictionary<string, double> { ["capacityM3"] = 10, ["initialM3"] = 4 });

        return state switch
        {
            "READY" => ready,
            "RUNNING" => ready.Start(1),
            "PAUSED" => ready.Start(1).Pause(2),
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null)
        };
    }

    private static LifecycleCommand Command(SimulatorInstance instance, int expectedStateVersion) =>
        new(instance.ProjectId, instance.Id, expectedStateVersion);
}
