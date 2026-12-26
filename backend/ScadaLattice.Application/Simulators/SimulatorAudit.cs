using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Writes one audit event for every attempt to change the simulator instances of a project (SC-02, SC-09).
/// The handlers <see cref="AuditedRegisterInstanceHandler"/> and <see cref="AuditedRemoveInstanceHandler"/>
/// share it, so both build the event in the same way. It wraps the access check and the use case, so a
/// denied or rejected attempt is recorded as well.
/// </summary>
/// <remarks>
/// The event is written after the operation, outside its unit of work. The reason is the stable error code;
/// exception messages and submitted values are never stored.
/// </remarks>
public sealed class SimulatorAudit
{
    private readonly ISimulatorAuditPort _audit;
    private readonly ICurrentUser _currentUser;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;

    public SimulatorAudit(
        ISimulatorAuditPort audit,
        ICurrentUser currentUser,
        ICorrelationContext correlation,
        TimeProvider timeProvider)
    {
        _audit = audit;
        _currentUser = currentUser;
        _correlation = correlation;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// Runs the operation and records its outcome: <c>SUCCEEDED</c>, <c>DENIED</c> for a caller without
    /// identity or permission, or <c>FAILED</c> with the error code of a rejected request. The rejection is
    /// thrown again unchanged, so the caller still gets the same error.
    /// </summary>
    /// <param name="action">One of <see cref="SimulatorAuditActions"/>.</param>
    /// <param name="projectId">Project named by the request.</param>
    /// <param name="instanceId">Instance named by the request, or null when the request creates one.</param>
    /// <param name="operation">The access check and the use case.</param>
    /// <param name="createdInstanceId">Reads the id of a newly created instance from the result.</param>
    public async Task<TResult> RunAsync<TResult>(
        string action,
        Guid projectId,
        Guid? instanceId,
        Func<CancellationToken, Task<TResult>> operation,
        Func<TResult, Guid>? createdInstanceId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(operation);

        TResult result;
        try
        {
            result = await operation(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (Rejection(exception) is { } rejection)
        {
            await WriteAsync(action, projectId, instanceId, rejection.Outcome, rejection.Reason, cancellationToken)
                .ConfigureAwait(false);
            throw;
        }

        await WriteAsync(
                action,
                projectId,
                createdInstanceId is null ? instanceId : createdInstanceId(result),
                SimulatorAuditOutcomes.Succeeded,
                reason: null,
                cancellationToken)
            .ConfigureAwait(false);
        return result;
    }

    // Only known rejections are recorded here. An unexpected failure is left to the error handler.
    private static (string Outcome, string Reason)? Rejection(Exception exception) => exception switch
    {
        UnauthenticatedException => (SimulatorAuditOutcomes.Denied, UnauthenticatedException.ErrorCode),
        ForbiddenException => (SimulatorAuditOutcomes.Denied, ForbiddenException.ErrorCode),
        DependencyUnavailableException => (SimulatorAuditOutcomes.Failed, DependencyUnavailableException.ErrorCode),
        SimulatorException simulatorError => (SimulatorAuditOutcomes.Failed, simulatorError.Code),
        ProjectException projectError => (SimulatorAuditOutcomes.Failed, projectError.Code),
        TagException tagError => (SimulatorAuditOutcomes.Failed, tagError.Code),
        _ => null
    };

    private Task WriteAsync(
        string action,
        Guid projectId,
        Guid? instanceId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        var instance = instanceId == Guid.Empty ? null : instanceId;
        return _audit.WriteAsync(
            new SimulatorAuditEvent(
                Guid.NewGuid(),
                _timeProvider.GetUtcNow(),
                string.IsNullOrWhiteSpace(userId) ? null : userId,
                action,
                projectId == Guid.Empty ? null : projectId,
                instance,
                instance?.ToString("D"),
                outcome,
                reason,
                _correlation.CorrelationId),
            cancellationToken);
    }
}