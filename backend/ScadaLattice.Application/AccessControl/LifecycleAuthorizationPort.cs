using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// SC-12 implementation of the SC-03 lifecycle authorization port. Starting, pausing, resuming, stopping and
/// resetting an instance controls the running process, so it requires <see cref="Permission.CommandExecute"/>,
/// which only the operator role has. The answer is translated for the lifecycle handler, which turns it into
/// 404 (not a member) or 403 (insufficient role).
/// </summary>
public sealed class LifecycleAuthorizationPort(ProjectAuthorizer authorizer) : ILifecycleAuthorizationPort
{
    /// <summary>The permission every lifecycle operation requires.</summary>
    public const Permission RequiredPermission = Permission.CommandExecute;

    public async Task<LifecycleAccess> CheckAsync(
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        cancellationToken.ThrowIfCancellationRequested();

        // A failure of the membership store is thrown by the authorizer and is never reported as a denial.
        var access = await authorizer.CheckAsync(userId, projectId, RequiredPermission, cancellationToken);

        return access switch
        {
            ProjectAccess.Allowed => LifecycleAccess.Allowed,
            ProjectAccess.NotAMember => LifecycleAccess.NotMember,
            ProjectAccess.InsufficientRole => LifecycleAccess.Forbidden,
            _ => throw new InvalidOperationException($"Unknown project access answer '{access}'.")
        };
    }
}
