namespace ScadaLattice.Infrastructure.ProjectRepository.InMemory;

using ScadaLattice.Domain.Project;

public sealed class InMemoryProjectRepository : IProjectRepository
{
    private readonly InMemoryProjectStore _store;

    public InMemoryProjectRepository(InMemoryProjectStore store)
    {
        _store = store;
    }

    public Task<ScadaProject?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        ProjectIds.Require(id);
        return _store.ReadAsync(
            projects => projects.TryGetValue(id, out var project) ? project.Copy() : null,
            cancellationToken);
    }

    public Task SaveAsync(ScadaProject project, int expectedConfigVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ProjectIds.Require(project.Id);

        return _store.MutateAsync(projects =>
        {
            if (!projects.TryGetValue(project.Id, out var current))
            {
                if (expectedConfigVersion != ProjectConfigVersions.NotStored)
                {
                    throw new ProjectNotFoundException(project.Id);
                }

                ProjectSaveRules.EnsureInsert(project, expectedConfigVersion);
                if (NameTaken(projects, project))
                {
                    throw new DuplicateProjectNameException(project.Ownership.UserId, project.Name);
                }

                projects[project.Id] = project.Copy();
                return;
            }

            ProjectSaveRules.EnsureUpdate(current, project, expectedConfigVersion);
            projects[project.Id] = project.Copy();
        }, cancellationToken);
    }

    public Task<IReadOnlyList<ScadaProject>> ListAsync(CancellationToken cancellationToken = default)
    {
        return _store.ReadAsync(
            projects => (IReadOnlyList<ScadaProject>)projects.Values
                .OrderBy(project => project.CreatedAt)
                .ThenBy(project => project.Id)
                .Select(project => project.Copy())
                .ToList(),
            cancellationToken);
    }

    public Task<bool> ExistsByNameAsync(string ownerId, string name, CancellationToken cancellationToken = default)
    {
        var normalizedOwner = ExternalUserIdRules.Normalize(ownerId);
        var normalizedName = ProjectNameRules.Normalize(name);
        return _store.ReadAsync(
            projects => projects.Values.Any(project =>
                string.Equals(project.Ownership.UserId, normalizedOwner, StringComparison.Ordinal)
                && string.Equals(project.Name, normalizedName, StringComparison.Ordinal)),
            cancellationToken);
    }

    private static bool NameTaken(Dictionary<Guid, ScadaProject> projects, ScadaProject project) =>
        projects.Values.Any(existing =>
            existing.Id != project.Id
            && string.Equals(existing.Ownership.UserId, project.Ownership.UserId, StringComparison.Ordinal)
            && string.Equals(existing.Name, project.Name, StringComparison.Ordinal));
}
