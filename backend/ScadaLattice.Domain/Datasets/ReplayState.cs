namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// Lifecycle state of a dataset replay (SC-11). A replay is <see cref="Ready"/> before it starts and keeps its
/// position while <see cref="Paused"/>. It ends in two ways that are deliberately told apart: <see cref="Stopped"/>
/// when somebody stopped it, and <see cref="Finished"/> when the rows of the segment ran out. The names follow a
/// simulator instance, so the two lifecycles read alike; the end of a file is the one state a simulator has no use for.
/// </summary>
public enum ReplayState
{
    Ready,
    Running,
    Paused,
    Stopped,

    /// <summary>The segment was played to its last row. A replay is never restarted on its own from here.</summary>
    Finished
}
