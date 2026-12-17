namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Operator of an interlock comparison. Text tokens are in <see cref="ComparisonOperators"/>.
/// Ordering operators apply only to numbers; a boolean supports only <see cref="Equal"/> and <see cref="NotEqual"/>.
/// </summary>
public enum ComparisonOperator
{
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual
}
