namespace ScadaLattice.Infrastructure.ProjectRepository;

using ScadaLattice.Domain.Project;

/// <summary>
/// <see cref="IProjectLookup"/> over whichever <see cref="IProjectRepository"/> is registered.
/// </summary>
public sealed class ProjectLookup : IProjectLookup
{
    private readonly IProjectRepository _repository;

    public ProjectLookup(IProjectRepository repository)
    {
        _repository = repository;
    }

    public async Task<bool> ExistsAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var project = await _repository.GetAsync(projectId, cancellationToken).ConfigureAwait(false);
        return project is not null;
    }

    public async Task<int?> GetConfigVersionAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var project = await _repository.GetAsync(projectId, cancellationToken).ConfigureAwait(false);
        return project?.ConfigVersion;
    }

    public async Task<int> RecordConfigurationChangeAsync(
        Guid projectId,
        int expectedConfigVersion,
        string changedBy,
        DateTimeOffset occurredAtUtc,
        CancellationToken cancellationToken = default)
    {
        var project = await _repository.GetAsync(projectId, cancellationToken).ConfigureAwait(false)
            ?? throw new ProjectNotFoundException(projectId);

        project.RecordConfigurationChange(expectedConfigVersion, changedBy, occurredAtUtc);
        await _repository.SaveAsync(project, expectedConfigVersion, cancellationToken).ConfigureAwait(false);
        return project.ConfigVersion;
    }
}
