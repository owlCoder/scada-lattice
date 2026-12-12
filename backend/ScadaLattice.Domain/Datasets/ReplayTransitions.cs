namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The transitions a replay allows. Anything else is refused with <see cref="ReplayStateTransitionException"/>
/// rather than silently ignored, so a caller cannot believe a replay is running when it is not.
/// </summary>
public static class ReplayTransitions
{
    /// <summary>The state after <paramref name="command"/>, or an exception when the transition is not allowed.</summary>
    /// <exception cref="ReplayStateTransitionException">The command does not apply to this state.</exception>
    public static ReplayState Next(ReplayState state, ReplayCommand command)
    {
        return (state, command) switch
        {
            (ReplayState.Ready, ReplayCommand.Start) => ReplayState.Running,
            (ReplayState.Running, ReplayCommand.Pause) => ReplayState.Paused,
            (ReplayState.Paused, ReplayCommand.Resume) => ReplayState.Running,
            (ReplayState.Ready or ReplayState.Running or ReplayState.Paused, ReplayCommand.Stop) => ReplayState.Stopped,
            (ReplayState.Running, ReplayCommand.Finish) => ReplayState.Finished,
            (ReplayState.Running or ReplayState.Paused or ReplayState.Stopped or ReplayState.Finished, ReplayCommand.Reset) => ReplayState.Ready,
            _ => throw new ReplayStateTransitionException(state, command)
        };
    }

    /// <summary>True when <paramref name="command"/> is allowed in <paramref name="state"/>.</summary>
    public static bool Allows(ReplayState state, ReplayCommand command)
    {
        try
        {
            Next(state, command);
            return true;
        }
        catch (ReplayStateTransitionException)
        {
            return false;
        }
    }
}
