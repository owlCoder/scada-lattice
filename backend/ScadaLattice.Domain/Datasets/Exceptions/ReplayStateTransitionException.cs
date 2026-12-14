namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// A replay was asked for something its state does not allow, for example a pause of a replay that was never
/// started. The replay keeps the state it had, so the caller can report the attempt and carry on.
/// </summary>
public sealed class ReplayStateTransitionException : DatasetException
{
    public const string ErrorCode = "REPLAY_STATE_INVALID";

    public ReplayStateTransitionException(ReplayState state, ReplayCommand command)
        : base(ErrorCode, $"A replay in state {state} cannot {command}.")
    {
        State = state;
        Command = command;
    }

    /// <summary>The state the replay was in; it did not change.</summary>
    public ReplayState State { get; }

    /// <summary>The command that was refused.</summary>
    public ReplayCommand Command { get; }
}
