namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// Lifecycle state of a simulator instance (specification 4.2). Registration only produces
/// <see cref="Ready"/>; every later transition belongs to SC-03.
/// </summary>
public enum InstanceState
{
    Created,
    Ready,
    Running,
    Paused,
    Stopped,
    Error
}
