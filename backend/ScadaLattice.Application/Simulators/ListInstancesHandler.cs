using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>Lists the simulator instances of one project, ordered by name (SC-02).</summary>
public sealed class ListInstancesHandler
{
    private readonly ISimulatorInstanceRepository _instances;
    private readonly IProjectLookup _projects;

    public ListInstancesHandler(ISimulatorInstanceRepository instances, IProjectLookup projects)
    {
        _instances = instances;
        _projects = projects;
    }

    public async Task<IReadOnlyList<SimulatorInstance>> HandleAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (!await _projects.ExistsAsync(projectId, cancellationToken).ConfigureAwait(false))
        {
            throw new ProjectNotFoundException(projectId);
        }

        return await _instances.ListAsync(projectId, cancellationToken).ConfigureAwait(false);
    }
}