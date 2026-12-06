namespace ScadaLattice.Application.Commands;

/// <summary>
/// Makes a repeated command request run at most once (specification 7, SC-S3 and AT-SC-06). The key is scoped to the
/// user, project and instance, so the same key of another user or instance is a different key.
/// </summary>
/// <remarks>
/// The first request with a scoped key runs <c>operation</c> and saves the result it returns, whatever the outcome:
/// succeeded, failed in the model, or rejected by a state, version or interlock check. A later request with the same
/// key and fingerprint gets the saved result without running the operation. The same key with another fingerprint
/// fails with <c>IdempotencyConflictException</c> and runs nothing. When the operation throws, nothing is saved and the
/// key stays free, so a failure without effect, such as an unavailable simulator, can be retried. Matching concurrent
/// requests share one execution. Identity and permission are checked by the caller before every call, including retries.
/// </remarks>
public interface ICommandIdempotencyPort
{
    /// <param name="userId">Authenticated caller.</param>
    /// <param name="projectId">Project of the instance.</param>
    /// <param name="instanceId">Instance the command is sent to.</param>
    /// <param name="idempotencyKey">Key already checked with <c>IdempotencyKeyRules</c>.</param>
    /// <param name="requestFingerprint">Stable fingerprint of the command id, arguments and expected state version.</param>
    /// <param name="operation">Work to run only when the scoped key has no saved result.</param>
    /// <param name="cancellationToken">Cancellation of the current call.</param>
    Task<ExecuteSimulatorCommandResult> ExecuteAsync(
        string userId,
        Guid projectId,
        Guid instanceId,
        string idempotencyKey,
        string requestFingerprint,
        Func<CancellationToken, Task<ExecuteSimulatorCommandResult>> operation,
        CancellationToken cancellationToken = default);
}
