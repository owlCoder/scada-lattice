using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// The final outcome of one command execution. The idempotency port stores it, so a repeated request with the same key
/// gets exactly this value back. A <see cref="CommandStatus.Rejected"/> or <see cref="CommandStatus.Failed"/> outcome
/// reaches the caller as a <see cref="CommandRejectedException"/> that carries this result.
/// </summary>
/// <param name="CommandExecutionId">The stored execution, linked from the audit events.</param>
/// <param name="Outcome"><see cref="CommandStatus.Succeeded"/>, <see cref="CommandStatus.Failed"/> or <see cref="CommandStatus.Rejected"/>.</param>
/// <param name="ReasonCode">A code from <see cref="CommandReasonCodes"/> for a rejection or failure, otherwise null.</param>
/// <param name="Reason">Readable reason for the GUI, otherwise null. Never contains submitted values.</param>
/// <param name="StateVersion">
/// The instance state version after the attempt: the new version after success, the current one otherwise.
/// Null when the attempt ended before the state was read.
/// </param>
/// <param name="CurrentState">The instance state when a state check refused the command, otherwise null.</param>
/// <param name="InterlockRuleId">The interlock rule that blocked the command, otherwise null.</param>
/// <param name="CorrelationId">The correlation id of the request that produced this outcome.</param>
public sealed record ExecuteSimulatorCommandResult(
    Guid CommandExecutionId,
    CommandStatus Outcome,
    string? ReasonCode,
    string? Reason,
    int? StateVersion,
    InstanceState? CurrentState,
    Guid? InterlockRuleId,
    string CorrelationId)
{
    public bool Succeeded => Outcome == CommandStatus.Succeeded;
}
