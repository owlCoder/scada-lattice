using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Audit action names for lifecycle operations, aligned with the SC-09 audit
/// model (category PROCESS, owner SC-03).
/// </summary>
public static class LifecycleAuditActions
{
    public const string Start = "instance.start";
    public const string Pause = "instance.pause";
    public const string Resume = "instance.resume";
    public const string Stop = "instance.stop";
    public const string Reset = "instance.reset";

    /// <summary>
    /// The runtime moved a running instance to Error because its model failed during a simulation
    /// step. Raised by the system, not by a caller, so the event has no actor.
    /// </summary>
    public const string Error = "instance.error";

    /// <summary>
    /// Returns the audit action for a lifecycle operation.
    /// </summary>
    public static string For(LifecycleOperation operation) => operation switch
    {
        LifecycleOperation.Start => Start,
        LifecycleOperation.Pause => Pause,
        LifecycleOperation.Resume => Resume,
        LifecycleOperation.Stop => Stop,
        LifecycleOperation.Reset => Reset,
        _ => throw new ArgumentOutOfRangeException(
            nameof(operation), operation, "Unknown lifecycle operation.")
    };
}

/// <summary>
/// Audit outcome values, matching the SC-01/SC-06 convention that the SC-09
/// adapters map to the audit outcome enum.
/// </summary>
public static class LifecycleAuditOutcomes
{
    /// <summary>The operation was applied.</summary>
    public const string Succeeded = "SUCCEEDED";

    /// <summary>The caller was unauthenticated or not permitted (401/403, hidden 404).</summary>
    public const string Denied = "DENIED";

    /// <summary>The operation was rejected or could not be completed (404/409/503).</summary>
    public const string Failed = "FAILED";
}

/// <summary>
/// Lifecycle audit reasons that have no matching application exception code.
/// </summary>
public static class LifecycleAuditReasons
{
    /// <summary>The simulator model threw during a simulation step (see <see cref="LifecycleAuditActions.Error"/>).</summary>
    public const string ModelFault = "MODEL_FAULT";
}
