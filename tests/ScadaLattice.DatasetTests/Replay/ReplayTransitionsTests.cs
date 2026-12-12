using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Replay;

public sealed class ReplayTransitionsTests
{
    [Theory]
    [InlineData(ReplayState.Ready, ReplayCommand.Start, ReplayState.Running)]
    [InlineData(ReplayState.Running, ReplayCommand.Pause, ReplayState.Paused)]
    [InlineData(ReplayState.Paused, ReplayCommand.Resume, ReplayState.Running)]
    [InlineData(ReplayState.Ready, ReplayCommand.Stop, ReplayState.Stopped)]
    [InlineData(ReplayState.Running, ReplayCommand.Stop, ReplayState.Stopped)]
    [InlineData(ReplayState.Paused, ReplayCommand.Stop, ReplayState.Stopped)]
    [InlineData(ReplayState.Running, ReplayCommand.Reset, ReplayState.Ready)]
    [InlineData(ReplayState.Paused, ReplayCommand.Reset, ReplayState.Ready)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Reset, ReplayState.Ready)]
    [InlineData(ReplayState.Running, ReplayCommand.Finish, ReplayState.Finished)]
    [InlineData(ReplayState.Finished, ReplayCommand.Reset, ReplayState.Ready)]
    public void AllowedCommand_LeadsToItsState(ReplayState state, ReplayCommand command, ReplayState expected)
    {
        Assert.Equal(expected, ReplayTransitions.Next(state, command));
        Assert.True(ReplayTransitions.Allows(state, command));
    }

    [Theory]
    [InlineData(ReplayState.Ready, ReplayCommand.Pause)]
    [InlineData(ReplayState.Ready, ReplayCommand.Resume)]
    [InlineData(ReplayState.Ready, ReplayCommand.Reset)]
    [InlineData(ReplayState.Running, ReplayCommand.Start)]
    [InlineData(ReplayState.Running, ReplayCommand.Resume)]
    [InlineData(ReplayState.Paused, ReplayCommand.Start)]
    [InlineData(ReplayState.Paused, ReplayCommand.Pause)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Start)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Pause)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Resume)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Stop)]
    [InlineData(ReplayState.Ready, ReplayCommand.Finish)]
    [InlineData(ReplayState.Paused, ReplayCommand.Finish)]
    [InlineData(ReplayState.Stopped, ReplayCommand.Finish)]
    [InlineData(ReplayState.Finished, ReplayCommand.Finish)]
    [InlineData(ReplayState.Finished, ReplayCommand.Start)]
    [InlineData(ReplayState.Finished, ReplayCommand.Pause)]
    [InlineData(ReplayState.Finished, ReplayCommand.Resume)]
    [InlineData(ReplayState.Finished, ReplayCommand.Stop)]
    public void RefusedCommand_LeavesTheStateAndSaysWhat(ReplayState state, ReplayCommand command)
    {
        Assert.False(ReplayTransitions.Allows(state, command));

        var exception = Assert.Throws<ReplayStateTransitionException>(() => ReplayTransitions.Next(state, command));

        Assert.Equal(ReplayStateTransitionException.ErrorCode, exception.Code);
        Assert.Equal(state, exception.State);
        Assert.Equal(command, exception.Command);
    }

    // A replay that was started, paused and resumed is running again, so the position it kept is played on.
    [Fact]
    public void PauseAndResume_ReturnToRunning()
    {
        var state = ReplayTransitions.Next(ReplayState.Ready, ReplayCommand.Start);
        state = ReplayTransitions.Next(state, ReplayCommand.Pause);
        state = ReplayTransitions.Next(state, ReplayCommand.Resume);

        Assert.Equal(ReplayState.Running, state);
    }

    // The end of the file and a stop by hand are different ends, so a caller can tell a replay that ran out
    // of rows from one somebody stopped.
    [Fact]
    public void AReplayThatRanOutOfRows_IsFinishedAndNotStopped()
    {
        var state = ReplayTransitions.Next(ReplayState.Running, ReplayCommand.Finish);

        Assert.Equal(ReplayState.Finished, state);
        Assert.NotEqual(ReplayState.Stopped, state);
    }

    // A finished replay plays again only after a reset, never by itself - no looping.
    [Fact]
    public void AFinishedReplay_PlaysAgainOnlyAfterAReset()
    {
        Assert.False(ReplayTransitions.Allows(ReplayState.Finished, ReplayCommand.Start));

        var state = ReplayTransitions.Next(ReplayState.Finished, ReplayCommand.Reset);

        Assert.Equal(ReplayState.Running, ReplayTransitions.Next(state, ReplayCommand.Start));
    }

    // Reset is the only way back to the beginning; a reset replay can be started again.
    [Fact]
    public void ResetThenStart_RunsFromTheBeginning()
    {
        var state = ReplayTransitions.Next(ReplayState.Stopped, ReplayCommand.Reset);

        Assert.Equal(ReplayState.Ready, state);
        Assert.Equal(ReplayState.Running, ReplayTransitions.Next(state, ReplayCommand.Start));
    }
}
