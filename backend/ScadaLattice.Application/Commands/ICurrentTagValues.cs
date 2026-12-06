using ScadaLattice.Domain.Commands.Interlocks;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Port for the current value and quality of tags of one simulator instance, read before interlock rules are checked.
/// </summary>
public interface ICurrentTagValues
{
    /// <summary>
    /// Returns the current value and quality of each requested key that has a value. A key without a value is absent
    /// from the result; the interlock check treats it as unverifiable. Keys are compared ordinally.
    /// Values of another project or instance are never returned.
    /// </summary>
    Task<IReadOnlyDictionary<string, CurrentTagValue>> GetAsync(
        Guid projectId,
        Guid instanceId,
        IReadOnlyCollection<string> tagKeys,
        CancellationToken cancellationToken = default);
}
