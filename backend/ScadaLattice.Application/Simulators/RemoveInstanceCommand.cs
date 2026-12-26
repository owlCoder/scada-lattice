namespace ScadaLattice.Application.Simulators;

/// <summary>Request to remove a simulator instance from a project (SC-02).</summary>
/// <param name="RequestedBy">Identifier of the user who asked for the removal; recorded with the configuration change.</param>
public sealed record RemoveInstanceCommand(Guid ProjectId, Guid InstanceId, string RequestedBy);