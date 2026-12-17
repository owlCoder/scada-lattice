using ScadaLattice.Domain.Commands.Interlocks;

namespace ScadaLattice.Domain.Commands;

/// <summary>
/// Reason codes a recorded command execution can end with, written to <see cref="CommandExecution.ReasonCode"/>, the
/// audit log and the <c>domainCode</c> of an API error. Codes of argument checks and interlocks are defined next to
/// their checks and repeated here. Failures before an execution is recorded (401, 403, 404, invalid idempotency key)
/// keep their own exception codes.
/// </summary>
public static class CommandReasonCodes
{
    /// <summary>The command is not declared in the simulator manifest (400).</summary>
    public const string CommandUnknown = UnknownCommandException.ErrorCode;

    /// <summary>Missing, undeclared or mistyped arguments (400).</summary>
    public const string ArgumentsInvalid = InvalidCommandArgumentsException.ErrorCode;

    /// <summary>A numeric argument outside its declared range (400).</summary>
    public const string ArgumentOutOfRange = CommandArgumentOutOfRangeException.ErrorCode;

    /// <summary>The instance is not in a state that accepts commands, see <see cref="CommandInstanceRules"/> (409).</summary>
    public const string StateConflict = "STATE_CONFLICT";

    /// <summary>The expected state version is not the current one (409, specification 4.3).</summary>
    public const string StateVersionConflict = "STATE_VERSION_CONFLICT";

    /// <summary>An interlock rule forbids the command (422).</summary>
    public const string InterlockActive = InterlockReasonCodes.Active;

    /// <summary>An interlock rule could not be checked, so the command is forbidden (422).</summary>
    public const string InterlockUnverifiable = InterlockReasonCodes.Unverifiable;

    /// <summary>The simulator model was called and refused the command (422).</summary>
    public const string SimulatorRejected = "SIMULATOR_REJECTED";

    /// <summary>The simulator or the runtime holding it is not reachable (503).</summary>
    public const string DependencyUnavailable = "DEPENDENCY_UNAVAILABLE";
}
