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

        // The use case orchestration (instance gate, domain transition, conditional update,
        // runtime activation and the final audit) follows in the next step of SC-03 member 2.
        _ = userId;
        throw new NotImplementedException("Lifecycle orchestration is not implemented yet.");
    }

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
                throw new SimulatorInstanceNotFoundException();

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

    /// <summary>
    /// The outcome is already decided when this is called, so the request token does not cancel the audit.
    /// A failure of the audit port is not swallowed.
    /// </summary>
    private Task WriteAuditAsync(LifecycleAuditEvent auditEvent) =>
        _audit.WriteAsync(auditEvent, CancellationToken.None);
}
