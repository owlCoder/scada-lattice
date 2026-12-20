using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Application;

// Test doubles for the ports used by LifecycleHandler. They stand in for the SC-12, SC-09, storage
// (member 4) and runtime (member 3) implementations, which are not part of SC-03 member 2's work.

internal sealed record CurrentUserStub(string? UserId) : ICurrentUser;

internal sealed class CorrelationStub : ICorrelationContext
{
    public string CorrelationId { get; init; } = "lifecycle-correlation";
}

internal sealed class FixedTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class AuthorizationStub : ILifecycleAuthorizationPort
{
    public LifecycleAccess Access { get; set; } = LifecycleAccess.Allowed;

    public Exception? Failure { get; set; }

    public List<(string UserId, Guid ProjectId)> Calls { get; } = new();

    public Task<LifecycleAccess> CheckAsync(
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((userId, projectId));
        return Failure is null ? Task.FromResult(Access) : Task.FromException<LifecycleAccess>(Failure);
    }
}

internal sealed class AuditStub : ILifecycleAuditPort
{
    private readonly object _gate = new();
    private readonly List<LifecycleAuditEvent> _events = new();

    public Exception? Failure { get; set; }

    /// <summary>Whether any write received a token that could cancel it.</summary>
    public bool ReceivedCancellableToken { get; private set; }

    public IReadOnlyList<LifecycleAuditEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }
    }

    public Task WriteAsync(LifecycleAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ReceivedCancellableToken |= cancellationToken.CanBeCanceled;

        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        lock (_gate)
        {
            _events.Add(auditEvent);
        }

        return Task.CompletedTask;
    }
}

/// <summary>Project-scoped in-memory store with an atomic, version-checked update.</summary>
internal sealed class InstanceStoreFake : ILifecycleInstanceStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, SimulatorInstance> _instances = new();

    public int GetCalls { get; private set; }

    public int UpdateCalls { get; private set; }

    /// <summary>
    /// Runs before each conditional update, inside the store's lock. Lets a test simulate another
    /// writer that changed the instance between the handler's read and its write.
    /// </summary>
    public Action<Dictionary<Guid, SimulatorInstance>>? BeforeUpdate { get; set; }

    /// <summary>
    /// Number (1-based) of the conditional update that fails, e.g. 2 for the restore after a
    /// runtime failure. It throws <see cref="FailingUpdateException"/> if set, otherwise returns false.
    /// </summary>
    public int? FailingUpdateCall { get; set; }

    public Exception? FailingUpdateException { get; set; }

    public void Seed(SimulatorInstance instance)
    {
        lock (_gate)
        {
            _instances[instance.Id] = instance;
        }
    }

    public SimulatorInstance? Stored(Guid instanceId)
    {
        lock (_gate)
        {
            return _instances.GetValueOrDefault(instanceId);
        }
    }

    public Task<SimulatorInstance?> GetAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            GetCalls++;
            var found = _instances.TryGetValue(instanceId, out var instance) && instance.ProjectId == projectId
                ? instance
                : null;
            return Task.FromResult(found);
        }
    }

    public Task<bool> TryUpdateAsync(
        SimulatorInstance instance,
        int expectedStateVersion,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            UpdateCalls++;
            var beforeUpdate = BeforeUpdate;
            BeforeUpdate = null;
            beforeUpdate?.Invoke(_instances);

            if (UpdateCalls == FailingUpdateCall)
            {
                return FailingUpdateException is null
                    ? Task.FromResult(false)
                    : Task.FromException<bool>(FailingUpdateException);
            }

            if (!_instances.TryGetValue(instance.Id, out var stored)
                || stored.ProjectId != instance.ProjectId
                || stored.StateVersion != expectedStateVersion)
            {
                return Task.FromResult(false);
            }

            _instances[instance.Id] = instance;
            return Task.FromResult(true);
        }
    }
}

/// <summary>Runtime with one exclusive gate per instance; records applied operations.</summary>
internal sealed class RuntimeFake : ISimulationRuntime
{
    private readonly object _gate = new();
    private readonly Dictionary<(Guid, Guid), SemaphoreSlim> _instanceGates = new();
    private readonly List<(Guid InstanceId, LifecycleOperation Operation)> _applied = new();

    public Exception? ApplyFailure { get; set; }

    public int ExclusiveCalls { get; private set; }

    public IReadOnlyList<(Guid InstanceId, LifecycleOperation Operation)> Applied
    {
        get
        {
            lock (_gate)
            {
                return _applied.ToList();
            }
        }
    }

    public async Task<T> RunExclusiveAsync<T>(
        Guid projectId,
        Guid instanceId,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ExclusiveCalls++;
        }

        var instanceGate = GetInstanceGate(projectId, instanceId);

        await instanceGate.WaitAsync(cancellationToken);
        try
        {
            return await work(cancellationToken);
        }
        finally
        {
            instanceGate.Release();
        }
    }

    public async Task ApplyAsync(
    SimulatorInstance updated,
    LifecycleOperation operation,
    CancellationToken cancellationToken = default)
    {
        var instanceGate = GetInstanceGate(updated.ProjectId, updated.Id);

        await instanceGate.WaitAsync(cancellationToken);

        try
        {
            ApplyCore(updated, operation);
        }
        finally
        {
            instanceGate.Release();
        }
    }

    public void ApplyUnderLock(
        SimulatorInstance updated,
        LifecycleOperation operation)
    {
        ApplyCore(updated, operation);
    }

    private void ApplyCore(
        SimulatorInstance updated,
        LifecycleOperation operation)
    {
        if (ApplyFailure is not null)
        {
            throw ApplyFailure;
        }

        lock (_gate)
        {
            _applied.Add((updated.Id, operation));
        }
    }

    private SemaphoreSlim GetInstanceGate(Guid projectId, Guid instanceId)
    {
        lock (_gate)
        {
            if (!_instanceGates.TryGetValue((projectId, instanceId), out var instanceGate))
            {
                instanceGate = new SemaphoreSlim(1, 1);
                _instanceGates[(projectId, instanceId)] = instanceGate;
            }

            return instanceGate;
        }
    }
}
