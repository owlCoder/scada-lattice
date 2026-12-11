namespace ScadaLattice.Application.HMI.Interfaces;

public interface IProjectAccessReader
{
    Task<ProjectRole?> GetRoleAsync(
        Guid projectId,
        string actorId,
        CancellationToken cancellationToken = default);
}
