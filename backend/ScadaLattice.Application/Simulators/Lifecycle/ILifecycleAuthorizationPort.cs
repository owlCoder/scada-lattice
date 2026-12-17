namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Decides whether a caller may run lifecycle operations (start, pause, resume,
/// stop, reset) on simulator instances of a project. Implemented by an adapter
/// over the SC-12 access control model; the application layer only sees the answer.
/// </summary>
public interface ILifecycleAuthorizationPort
{
    /// <summary>
    /// Checks the caller's access to lifecycle operations in the given project.
    /// A dependency failure must be thrown, not reported as a denial.
    /// </summary>
    Task<LifecycleAccess> CheckAsync(
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Result of a lifecycle access check.
/// </summary>
public enum LifecycleAccess
{
    /// <summary>The caller is a project member with the lifecycle permission.</summary>
    Allowed,

    /// <summary>The caller is a project member but lacks the lifecycle permission (403).</summary>
    Forbidden,

    /// <summary>
    /// The caller is not a member of the project. Reported as not found (404)
    /// so that the existence of the project or instance is not disclosed.
    /// </summary>
    NotMember
}
