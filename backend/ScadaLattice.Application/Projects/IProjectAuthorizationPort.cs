namespace ScadaLattice.Application.Projects;

/// <summary>
/// Authorization boundary used by project use cases. Permission rules are provided by SC-12.
/// </summary>
public interface IProjectAuthorizationPort
{
    /// <summary>
    /// Checks whether an authenticated user may perform the requested action.
    /// Pass null for projectId when checking Create; Read and Copy target an existing project.
    /// A dependency failure must be reported as an exception, not as a denied permission.
    /// </summary>
    Task<bool> IsAllowedAsync(
        string userId,
        ProjectAction action,
        Guid? projectId,
        CancellationToken cancellationToken = default);
}
