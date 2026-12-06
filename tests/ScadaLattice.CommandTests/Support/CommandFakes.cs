using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.CommandTests.Support;

internal sealed class FixedTimeProvider : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public string? UserId { get; set; }
}

internal sealed class FakeCorrelation : ICorrelationContext
{
    public string CorrelationId { get; set; } = "corr-1";
}

/// <summary>Roles by user: a user without an entry is not a project member.</summary>
internal sealed class FakeCommandAuthorization : ICommandAuthorizationPort
{
    private readonly Dictionary<(string UserId, Guid ProjectId), CommandAccess> _access = new();

    public void Set(string userId, Guid projectId, CommandAccess access) => _access[(userId, projectId)] = access;

    public Task<CommandAccess> CheckAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_access.TryGetValue((userId, projectId), out var access) ? access : CommandAccess.NotMember);

    public Task<bool> CanViewAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_access.ContainsKey((userId, projectId)) && _access[(userId, projectId)] != CommandAccess.NotMember);
}

/// <summary>
/// Runtime stand-in: holds the state and version of each instance and applies commands atomically under one lock,
/// as the gateway contract requires. Records every applied command so tests can prove a refused one had no effect.
/// </summary>
internal sealed class FakeInstanceGateway : IInstanceCommandGateway
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, InstanceRuntimeState> _states = new();

    public List<(Guid InstanceId, string CommandId, IReadOnlyDictionary<string, SimulatorValue> Args)> Applied { get; } = new();

    /// <summary>When set, the model refuses the next command with this reason.</summary>
    public string? RefuseNextWith { get; set; }

    public bool Unavailable { get; set; }

    /// <summary>Awaited after the early state read, so tests can hold two requests there at once.</summary>
    public Func<Task>? AfterGetState { get; set; }

    /// <summary>Called right after a command was applied, for example to cancel the request at that moment.</summary>
    public Action? AfterApply { get; set; }

    public void Set(Guid instanceId, InstanceState state, int version)
    {
        lock (_gate)
        {
            _states[instanceId] = new InstanceRuntimeState(state, version);
        }
    }

    public InstanceRuntimeState StateOf(Guid instanceId)
    {
        lock (_gate)
        {
            return _states[instanceId];
        }
    }

    public async Task<InstanceRuntimeState> GetStateAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default)
    {
        if (Unavailable)
        {
            throw new DependencyUnavailableException();
        }

        var state = StateOf(instanceId);
        if (AfterGetState is not null)
        {
            await AfterGetState();
        }

        return state;
    }

    public Task<InstanceCommandOutcome> ExecuteAsync(
        Guid projectId,
        Guid instanceId,
        string commandId,
        IReadOnlyDictionary<string, SimulatorValue> args,
        int expectedStateVersion,
        CancellationToken cancellationToken = default)
    {
        if (Unavailable)
        {
            throw new DependencyUnavailableException();
        }

        lock (_gate)
        {
            var current = _states[instanceId];
            if (!CommandInstanceRules.AcceptsCommands(current.State))
            {
                return Task.FromResult(InstanceCommandOutcome.StateConflict(current.State, current.StateVersion));
            }

            if (current.StateVersion != expectedStateVersion)
            {
                return Task.FromResult(InstanceCommandOutcome.VersionConflict(current.State, current.StateVersion));
            }

            if (RefuseNextWith is { } reason)
            {
                RefuseNextWith = null;
                return Task.FromResult(InstanceCommandOutcome.RejectedByModel(current.State, current.StateVersion, reason));
            }

            var next = current with { StateVersion = current.StateVersion + 1 };
            _states[instanceId] = next;
            Applied.Add((instanceId, commandId, args));
            AfterApply?.Invoke();
            return Task.FromResult(InstanceCommandOutcome.Applied(next.State, next.StateVersion));
        }
    }
}

internal sealed class FakeCommandAudit : ICommandAuditPort
{
    public List<CommandAuditEvent> Events { get; } = new();

    /// <summary>When true, the next write fails, as an unreachable audit service would.</summary>
    public bool FailNext { get; set; }

    public Task WriteAsync(CommandAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (FailNext)
        {
            FailNext = false;
            throw new DependencyUnavailableException();
        }

        Events.Add(auditEvent);
        return Task.CompletedTask;
    }
}
