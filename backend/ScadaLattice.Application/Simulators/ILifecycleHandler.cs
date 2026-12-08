
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Executes simulator lifecycle operations within the caller's project scope.
/// </summary>
public interface ILifecycleHandler
{
    /// <summary>
    /// Checks authentication and project authorization before exposing
    /// instance-specific information. Returns only a confirmed operation result.
    /// </summary>
    Task<LifecycleResult> HandleAsync(
        LifecycleCommand command,
        LifecycleOperation operation,
        CancellationToken cancellationToken = default);
}
