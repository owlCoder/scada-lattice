namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Sends the audit events of the simulator operations (SC-02) to SC-09 without depending on its storage.
/// The SC-09 team implements this port with an adapter over the audit store.
/// </summary>
public interface ISimulatorAuditPort
{
    /// <summary>Completes when the audit service accepts the event. A delivery failure is thrown, never ignored.</summary>
    Task WriteAsync(SimulatorAuditEvent auditEvent, CancellationToken cancellationToken = default);
}

/// <summary>
/// One audited attempt to register or remove a simulator instance. It never carries credentials, tokens,
/// submitted values or exception messages.
/// </summary>
/// <param name="EventId">Unique id of this event.</param>
/// <param name="OccurredAt">Real time of the event in UTC, offset +00:00. Not the simulation time.</param>
/// <param name="ActorId">Authenticated user, or null for an unauthenticated attempt. Never empty text.</param>
/// <param name="Action">One of <see cref="SimulatorAuditActions"/>.</param>
/// <param name="ProjectId">Project the request addressed, or null when the request named none.</param>
/// <param name="InstanceId">Instance that was registered or addressed, or null when no instance is known.</param>
/// <param name="ResourceId">The instance id as text (format D), or null when no instance is known.</param>
/// <param name="Outcome">One of <see cref="SimulatorAuditOutcomes"/>.</param>
/// <param name="Reason">Stable upper-case error code for DENIED and FAILED, null for SUCCEEDED.</param>
/// <param name="CorrelationId">Id linking the request, the response and this event.</param>
public sealed record SimulatorAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string? ActorId,
    string Action,
    Guid? ProjectId,
    Guid? InstanceId,
    string? ResourceId,
    string Outcome,
    string? Reason,
    string CorrelationId);

/// <summary>Audit actions of SC-02. Both change the configuration of a project.</summary>
public static class SimulatorAuditActions
{
    public const string Register = "simulator.instance.register";
    public const string Remove = "simulator.instance.remove";
}

/// <summary>Audit outcomes, the same values as the SC-09 audit model.</summary>
public static class SimulatorAuditOutcomes
{
    public const string Succeeded = "SUCCEEDED";

    /// <summary>Not signed in or no permission (401, 403).</summary>
    public const string Denied = "DENIED";

    /// <summary>Every other rejected request (400, 404, 409, 422, 503).</summary>
    public const string Failed = "FAILED";
}