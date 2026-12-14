namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// What is asked of a replay. <see cref="Reset"/> returns it to the beginning of the segment. <see cref="Finish"/>
/// is not asked by a user: the replay itself reports that the rows ran out.
/// </summary>
public enum ReplayCommand
{
    Start,
    Pause,
    Resume,
    Stop,
    Reset,
    Finish
}
