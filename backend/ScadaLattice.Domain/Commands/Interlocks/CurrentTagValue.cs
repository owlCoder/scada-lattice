using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// The current value of one tag as the interlock check sees it: the last value, if any, and its quality.
/// Only a <see cref="TagQuality.Good"/> value with a value present can be trusted to allow a command.
/// </summary>
public sealed record CurrentTagValue(TagValue? Value, TagQuality Quality)
{
    /// <summary>Whether the value may be used to decide that a command is safe.</summary>
    public bool IsTrusted => Value is not null && Quality == TagQuality.Good;
}
