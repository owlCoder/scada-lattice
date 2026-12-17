using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Commands;

/// <summary>Reads command targets without advancing the simulation. The version comes from the runtime that applies commands.</summary>
public interface ICommandTargetReader
{
    Task<IReadOnlyList<CommandTargetSnapshot>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);
}

public sealed record CommandTargetSnapshot(
    Guid InstanceId,
    string Name,
    InstanceState State,
    int StateVersion,
    IReadOnlyList<CommandDescriptor> Commands,
    IReadOnlyList<TagSample> Samples);
