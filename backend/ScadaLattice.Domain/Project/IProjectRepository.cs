namespace ScadaLattice.Domain.Project;

/// <summary>
/// Port for storing projects. <see cref="SaveAsync"/> checks the expected configuration version and writes nothing on conflict.
/// Pass <see cref="ProjectConfigVersions.NotStored"/> when inserting a project that has not been stored yet.
/// </summary>
public interface IProjectRepository
{
    Task<ScadaProject?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task SaveAsync(ScadaProject project, int expectedConfigVersion, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScadaProject>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// True when this owner already has a project with the name. The name is trimmed the same way it is stored.
    /// An invalid name or user id fails with the same exception as project creation.
    /// </summary>
    Task<bool> ExistsByNameAsync(string ownerId, string name, CancellationToken cancellationToken = default);
}
