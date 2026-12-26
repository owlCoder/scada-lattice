using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Runs a lifecycle operation (start, pause, resume, stop, reset) on a simulator instance.
/// The caller's identity and project access are checked on the server before anything about the
/// instance is read, and every outcome is audited.
/// </summary>
public sealed class LifecycleHandler : ILifecycleHandler
{
    /// <summary>Audit reason for an unexpected runtime failure; never carries exception details.</summary>
    private const string InternalErrorReason = "INTERNAL_ERROR";

    private readonly ICurrentUser _currentUser;
    private readonly ICorrelationContext _correlation;
    private readonly ILifecycleAuthorizationPort _authorization;
    private readonly ILifecycleAuditPort _audit;
    private readonly ILifecycleInstanceStore _store;
    private readonly ISimulationRuntime _runtime;
    private readonly TimeProvider _timeProvider;

    public LifecycleHandler(
        ICurrentUser currentUser,
        ICorrelationContext correlation,
        ILifecycleAuthorizationPort authorization,
        ILifecycleAuditPort audit,
        ILifecycleInstanceStore store,
        ISimulationRuntime runtime,
        TimeProvider timeProvider)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<LifecycleResult> HandleAsync(
        LifecycleCommand command,
        LifecycleOperation operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!Enum.IsDefined(operation))
        {
            throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown lifecycle operation.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var userId = await AuthorizeAsync(command, operation, cancellationToken);

        // Lifecycle changes, simulation ticks and SC-06 commands on one instance are serialized by
        // the runtime's per-instance gate, so the read, the check and the write below see one state.
        return await _runtime.RunExclusiveAsync(
            command.ProjectId,
            command.InstanceId,
            gateToken => ExecuteAsync(userId, command, operation, gateToken),
            cancellationToken);
    }

    /// <summary>
    /// Runs the operation while the instance gate is held: load, apply the domain rule, store the new
    /// snapshot conditionally, activate it in the runtime, and audit the real outcome. A rejected
    /// operation leaves the stored instance and the live model unchanged.
    /// </summary>
    private async Task<LifecycleResult> ExecuteAsync(
        string userId,
        LifecycleCommand command,
        LifecycleOperation operation,
        CancellationToken cancellationToken)
    {
        var current = await _store.GetAsync(command.ProjectId, command.InstanceId, cancellationToken);
        if (current is null)
        {
            await WriteFailedAsync(userId, command, operation, SimulatorInstanceNotFoundException.ErrorCode, null);
            throw new SimulatorInstanceNotFoundException(command.InstanceId);
        }

        SimulatorInstance next;
        try
        {
            next = Apply(current, operation, command.ExpectedStateVersion);
        }
        catch (SimulatorException exception)
        {
            // STATE_VERSION_CONFLICT, STATE_CONFLICT or INSTANCE_INVALID: nothing has been written.
            await WriteFailedAsync(userId, command, operation, exception.Code, current);
            throw;
        }

        // Past this point the change is committed step by step; a cancelled request must not stop
        // halfway, so the remaining steps do not use the request token.
        cancellationToken.ThrowIfCancellationRequested();

        if (!await _store.TryUpdateAsync(next, command.ExpectedStateVersion, CancellationToken.None))
        {
            var latest = await _store.GetAsync(command.ProjectId, command.InstanceId, CancellationToken.None);
            if (latest is null)
            {
                await WriteFailedAsync(userId, command, operation, SimulatorInstanceNotFoundException.ErrorCode, current);
                throw new SimulatorInstanceNotFoundException(command.InstanceId);
            }

            await WriteFailedAsync(userId, command, operation, StateVersionConflictException.ErrorCode, current);
            throw new StateVersionConflictException(command.ExpectedStateVersion, latest.StateVersion);
        }

        try
        {
            _runtime.ApplyUnderLock(next, operation);
        }
        catch (Exception exception)
        {
            // The runtime did not apply the change: restore the previous snapshot so that the stored
            // state does not claim an effect that never happened. No false success is reported.
            var restored = await TryRestoreAsync(current, next.StateVersion);

            var reason = exception is DependencyUnavailableException
                ? DependencyUnavailableException.ErrorCode
                : InternalErrorReason;

            // If the restore failed, the store still holds the new state although the runtime never
            // applied it. The audit then names that stored state (NewState/NewStateVersion), so the
            // inconsistent instance can be found and recovered. After a successful restore they stay empty.
            await WriteFailedAsync(userId, command, operation, reason, current, restored ? null : next);

            // The caller always gets the original runtime error: it is the real cause.
            throw;
        }

        await WriteAuditAsync(new LifecycleAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: userId,
            ProjectId: command.ProjectId,
            InstanceId: command.InstanceId,
            Action: LifecycleAuditActions.For(operation),
            Outcome: LifecycleAuditOutcomes.Succeeded,
            Reason: null,
            CorrelationId: _correlation.CorrelationId,
            PreviousState: StateName(current.State),
            NewState: StateName(next.State),
            PreviousStateVersion: current.StateVersion,
            NewStateVersion: next.StateVersion));

        return new LifecycleResult(next.Id, next.State, next.StateVersion, next.SimulatedAt);
    }

    /// <summary>Delegates the transition rules and the version check to the domain model.</summary>
    private static SimulatorInstance Apply(
        SimulatorInstance current,
        LifecycleOperation operation,
        int expectedStateVersion) => operation switch
    {
        LifecycleOperation.Start => current.Start(expectedStateVersion),
        LifecycleOperation.Pause => current.Pause(expectedStateVersion),
        LifecycleOperation.Resume => current.Resume(expectedStateVersion),
        LifecycleOperation.Stop => current.Stop(expectedStateVersion),
        LifecycleOperation.Reset => current.Reset(expectedStateVersion),
        _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, "Unknown lifecycle operation.")
    };

    /// <summary>
    /// Security gate: identity first, then project membership and permission. A caller who is not a
    /// project member gets the same not-found answer as for a missing instance, so nothing is disclosed.
    /// Returns the authenticated user id.
    /// </summary>
    private async Task<string> AuthorizeAsync(
        LifecycleCommand command,
        LifecycleOperation operation,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await WriteDeniedAsync(null, command, operation, UnauthenticatedException.ErrorCode);
            throw new UnauthenticatedException();
        }

        var access = await _authorization.CheckAsync(userId, command.ProjectId, cancellationToken);
        switch (access)
        {
            case LifecycleAccess.Allowed:
                return userId;

            case LifecycleAccess.NotMember:
                await WriteDeniedAsync(userId, command, operation, ForbiddenException.ErrorCode);
                throw new SimulatorInstanceNotFoundException(command.InstanceId);

            case LifecycleAccess.Forbidden:
                await WriteDeniedAsync(userId, command, operation, ForbiddenException.ErrorCode);
                throw new ForbiddenException();

            default:
                throw new InvalidOperationException($"Unknown lifecycle access answer '{access}'.");
        }
    }

    private Task WriteDeniedAsync(
        string? actorId,
        LifecycleCommand command,
        LifecycleOperation operation,
        string reason) =>
        WriteAuditAsync(new LifecycleAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            ProjectId: command.ProjectId,
            InstanceId: command.InstanceId,
            Action: LifecycleAuditActions.For(operation),
            Outcome: LifecycleAuditOutcomes.Denied,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId));

    private Task WriteFailedAsync(
        string actorId,
        LifecycleCommand command,
        LifecycleOperation operation,
        string reason,
        SimulatorInstance? current,
        SimulatorInstance? storedAfterFailure = null) =>
        WriteAuditAsync(new LifecycleAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            ProjectId: command.ProjectId,
            InstanceId: command.InstanceId,
            Action: LifecycleAuditActions.For(operation),
            Outcome: LifecycleAuditOutcomes.Failed,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId,
            PreviousState: current is null ? null : StateName(current.State),
            NewState: storedAfterFailure is null ? null : StateName(storedAfterFailure.State),
            PreviousStateVersion: current?.StateVersion,
            NewStateVersion: storedAfterFailure?.StateVersion));

    /// <summary>
    /// Puts the previous snapshot back after a runtime failure. Returns whether it worked.
    /// A store exception is deliberately not propagated here: it must not hide the original runtime
    /// error that is rethrown to the caller. It is not lost either, because the failed audit then
    /// records the state that remained stored.
    /// </summary>
    private async Task<bool> TryRestoreAsync(SimulatorInstance previous, int currentStateVersion)
    {
        try
        {
            return await _store.TryUpdateAsync(previous, currentStateVersion, CancellationToken.None);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>State names as the REST contract shows them, e.g. READY or RUNNING.</summary>
    private static string StateName(InstanceState state) => state.ToString().ToUpperInvariant();

    /// <summary>
    /// The outcome is already decided when this is called, so the request token does not cancel the audit.
    /// A failure of the audit port is not swallowed.
    /// </summary>
    private Task WriteAuditAsync(LifecycleAuditEvent auditEvent) =>
        _audit.WriteAsync(auditEvent, CancellationToken.None);
}
