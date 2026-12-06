namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>What an <see cref="InterlockCondition"/> checks.</summary>
public enum InterlockConditionKind
{
    /// <summary>A declared prohibition of operation, switched on and off by a person.</summary>
    ManualBlock,

    /// <summary>A comparison of the current value of a tag of the same instance with a constant.</summary>
    TagComparison
}
