
using System.ComponentModel.DataAnnotations;

namespace ScadaLattice.Adapters.Rest.Simulators;

/// <summary>
/// Request body for simulator instance lifecycle operations.
/// </summary>
public sealed record LifecycleRequest
{
    /// <summary>
    /// State version expected by the caller.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int ExpectedStateVersion { get; init; }
}
