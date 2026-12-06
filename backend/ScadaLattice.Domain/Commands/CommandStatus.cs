namespace ScadaLattice.Domain.Commands;

/// <summary>
/// Lifecycle of one command execution (specification 4.2): <see cref="Received"/> → <see cref="Validated"/> →
/// <see cref="Accepted"/> → <see cref="Executing"/> → <see cref="Succeeded"/> or <see cref="Failed"/>.
/// <see cref="Rejected"/> is reachable only before execution starts, so a rejected command never reaches the model.
/// </summary>
public enum CommandStatus
{
    /// <summary>The request was taken in and recorded; nothing has been checked yet.</summary>
    Received,

    /// <summary>Identity, authorization, command, argument types and ranges passed.</summary>
    Validated,

    /// <summary>Instance state, state version and interlocks allow the command right now.</summary>
    Accepted,

    /// <summary>The command was handed to the simulator.</summary>
    Executing,

    /// <summary>The simulator applied the command.</summary>
    Succeeded,

    /// <summary>The simulator was called but did not apply the command.</summary>
    Failed,

    /// <summary>A check failed before execution. The command had no effect.</summary>
    Rejected
}
