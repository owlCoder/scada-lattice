using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Copies configuration sections from one existing project into another for the copy-project use case.
/// Runs in the caller's transaction; it creates no project, writes no audit and does not change configuration versions.
/// </summary>
public sealed class ProjectConfigurationCopyService : IProjectConfigurationCopyPort
{
    private readonly IProjectRepository _repository;
    private readonly ProjectTransferService _transfer;

    public ProjectConfigurationCopyService(IProjectRepository repository, ProjectTransferService transfer)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _transfer = transfer ?? throw new ArgumentNullException(nameof(transfer));
    }

    public async Task CopyAsync(
        Guid sourceProjectId,
        Guid destinationProjectId,
        CancellationToken cancellationToken = default)
    {
        if (sourceProjectId == destinationProjectId)
        {
            throw new ArgumentException("Source and destination must be different projects.", nameof(destinationProjectId));
        }

        var source = await RequireAsync(sourceProjectId, cancellationToken).ConfigureAwait(false);
        await RequireAsync(destinationProjectId, cancellationToken).ConfigureAwait(false);

        var snapshot = await _transfer.CreateSnapshotAsync(source, cancellationToken).ConfigureAwait(false);
        await _transfer.ImportAsync(snapshot, destinationProjectId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ScadaProject> RequireAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var project = projectId == Guid.Empty
            ? null
            : await _repository.GetAsync(projectId, cancellationToken).ConfigureAwait(false);
        return project ?? throw new ProjectNotFoundException(projectId);
    }
}
