namespace ScadaLattice.Application.Commands;

/// <summary>
/// Sends command audit events to SC-09 without depending on its storage (specification 9.2 and 9.4).
/// </summary>
/// <remarks>The SC-09 adapter writes category <c>PROCESS</c> and action <see cref="CommandAuditEvent.ExecuteAction"/>.</remarks>
public interface ICommandAuditPort
{
    /// <summary>Completes when the audit service accepts the event. A delivery failure is reported, never ignored.</summary>
    Task WriteAsync(CommandAuditEvent auditEvent, CancellationToken cancellationToken = default);
}

/// <summary>
/// One command audit event, shaped like the reference event in specification 9.4.
/// </summary>
/// <param name="EventId">Unique id of this event.</param>
/// <param name="OccurredAt">Real time of the event in UTC, offset +00:00.</param>
/// <param name="ActorId">Authenticated user, or null for an unauthenticated attempt.</param>
/// <param name="ProjectId">Project the command was sent to.</param>
/// <param name="InstanceId">Instance the command was sent to.</param>
/// <param name="CommandExecutionId">The stored execution (resourceId in 9.4), or null when none was recorded.</param>
/// <param name="CommandId">The command, for example set_pump, or null when the request had none.</param>
/// <param name="Outcome">One of <see cref="CommandAuditOutcomes"/>.</param>
/// <param name="Reason">Reason code for DENIED and FAILED, null for SUCCEEDED. Never a secret or an internal detail.</param>
/// <param name="CorrelationId">Id linking the request, the response and this event.</param>
/// <param name="PreviousStateVersion">The expected state version of the instance before the command, when known.</param>
/// <param name="NewStateVersion">The state version the command produced, only for SUCCEEDED.</param>
public sealed record CommandAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string? ActorId,
    Guid ProjectId,
    Guid InstanceId,
    Guid? CommandExecutionId,
    string? CommandId,
    string Outcome,
    string? Reason,
    string CorrelationId,
    int? PreviousStateVersion,
    int? NewStateVersion)
{
    /// <summary>The audit action of a command, reserved for SC-06 in the SC-09 audit model.</summary>
    public const string ExecuteAction = "command.execute";

    public string Action => ExecuteAction;
}

/// <summary>Audit outcomes, the same values as the SC-09 audit model.</summary>
public static class CommandAuditOutcomes
{
    public const string Succeeded = "SUCCEEDED";

    /// <summary>Not signed in or no permission.</summary>
    public const string Denied = "DENIED";

    /// <summary>Every other unsuccessful outcome.</summary>
    public const string Failed = "FAILED";
}
