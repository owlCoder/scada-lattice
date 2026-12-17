namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>Reason codes of a blocked command, written to <see cref="CommandExecution.ReasonCode"/> and the audit log.</summary>
public static class InterlockReasonCodes
{
    /// <summary>An interlock rule holds and forbids the command.</summary>
    public const string Active = "INTERLOCK_ACTIVE";

    /// <summary>
    /// A rule could not be checked: a tag it needs is missing or not GOOD (STALE, BAD, UNCERTAIN), or a value has
    /// another type than the rule. The safe state is to forbid the command.
    /// </summary>
    public const string Unverifiable = "INTERLOCK_UNVERIFIABLE";
}
