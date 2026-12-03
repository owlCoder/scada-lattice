namespace ScadaLattice.Application.Projects;

/// <summary>
/// Coordinates repeat-safe execution of project creation, copying and import.
/// </summary>
public interface IProjectIdempotencyPort
{
    /// <summary>
    /// Executes the operation once for a key scoped to the user and action, or returns its saved result.
    /// Matching concurrent requests share one execution. A different fingerprint for the same scoped key
    /// must be rejected as a conflict without invoking the operation.
    /// Authentication and authorization must be checked by the caller before every call, including retries.
    /// </summary>
    /// <remarks>
    /// A failed execution must not be recorded as successful. Durable implementations must coordinate
    /// the project write and the saved result atomically so a restart cannot cause a duplicate effect.
    /// </remarks>
    /// <param name="userId">Authenticated caller identifier.</param>
    /// <param name="action">Create, Copy or Import; each action has a separate key scope.</param>
    /// <param name="idempotencyKey">Validated key supplied by the caller.</param>
    /// <param name="requestFingerprint">
    /// Stable fingerprint of the normalized request data, including the source project ID for Copy.
    /// </param>
    /// <param name="operation">Work to execute only when this scoped key has no saved result.</param>
    /// <param name="cancellationToken">Cancellation of the current call.</param>
    Task<TResult> ExecuteAsync<TResult>(
        string userId,
        ProjectAction action,
        string idempotencyKey,
        string requestFingerprint,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TResult : notnull;
}
