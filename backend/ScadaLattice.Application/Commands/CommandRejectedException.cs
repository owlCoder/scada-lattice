using ScadaLattice.Domain.Commands;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// A command was received and recorded but did not succeed. <see cref="CommandException.Code"/> is the reason code
/// (<see cref="CommandReasonCodes"/>), so the API maps it to 400, 409, 422 or 503 and returns
/// <see cref="Result"/> details such as the execution id, the current state or the blocking interlock rule.
/// </summary>
/// <remarks>
/// When the rejection came from an argument check, <see cref="Exception.InnerException"/> is the original exception,
/// for example <see cref="InvalidCommandArgumentsException"/> with the argument name for the field details.
/// </remarks>
public sealed class CommandRejectedException : CommandException
{
    public CommandRejectedException(ExecuteSimulatorCommandResult result, Exception? innerException = null)
        : base(RequireReasonCode(result), result.Reason ?? "The command was not executed.", innerException)
    {
        Result = result;
    }

    public ExecuteSimulatorCommandResult Result { get; }

    public Guid CommandExecutionId => Result.CommandExecutionId;

    private static string RequireReasonCode(ExecuteSimulatorCommandResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Succeeded || string.IsNullOrEmpty(result.ReasonCode))
        {
            throw new ArgumentException("Only a rejected or failed result with a reason code can be raised.", nameof(result));
        }

        return result.ReasonCode;
    }
}
