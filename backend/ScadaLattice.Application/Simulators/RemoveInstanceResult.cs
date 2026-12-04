namespace ScadaLattice.Application.Simulators;

/// <summary>Outcome of a removal.</summary>
/// <param name="ProjectConfigVersion">Project configuration version after the removal.</param>
/// <param name="RemovedTagCount">How many tags of the instance were removed from the tag registry.</param>
public sealed record RemoveInstanceResult(Guid InstanceId, int ProjectConfigVersion, int RemovedTagCount);