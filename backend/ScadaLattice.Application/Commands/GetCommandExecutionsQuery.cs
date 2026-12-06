using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Commands;

/// <summary>One page of an instance's command history, newest first.</summary>
public sealed record GetCommandExecutionsQuery(
    Guid ProjectId,
    Guid InstanceId,
    int Page = 1,
    int PageSize = CommandExecutionPage.DefaultPageSize);

/// <summary>One command execution of an instance.</summary>
public sealed record GetCommandExecutionQuery(Guid ProjectId, Guid InstanceId, Guid ExecutionId);

/// <summary>A page of command history for the GUI.</summary>
public sealed record CommandExecutionPageResult(
    IReadOnlyList<CommandExecutionSummary> Items,
    int Page,
    int PageSize,
    int TotalCount);

/// <summary>
/// One command execution as the GUI shows it: who sent which command, when, with what outcome and why.
/// <see cref="ReceivedAt"/> and <see cref="CompletedAt"/> are real UTC times, never simulation time.
/// </summary>
public sealed record CommandExecutionSummary(
    Guid CommandExecutionId,
    string CommandId,
    IReadOnlyDictionary<string, TagValue> Args,
    string ActorId,
    CommandStatus Outcome,
    string? ReasonCode,
    string? Reason,
    int ExpectedStateVersion,
    int? ResultingStateVersion,
    string CorrelationId,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? CompletedAt)
{
    public static CommandExecutionSummary From(CommandExecution execution)
    {
        ArgumentNullException.ThrowIfNull(execution);
        return new CommandExecutionSummary(
            execution.Id,
            execution.CommandId,
            execution.Args,
            execution.ActorId,
            execution.Status,
            execution.ReasonCode,
            execution.Reason,
            execution.ExpectedStateVersion,
            execution.ResultingStateVersion,
            execution.CorrelationId,
            execution.ReceivedAt,
            execution.CompletedAt);
    }
}
