using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Restricts an interlock rule to command requests whose argument satisfies <c>argument op value</c>,
/// for example <c>enabled == true</c>, so that a rule against starting a pump does not block stopping it. Immutable.
/// </summary>
public sealed class ArgumentCondition
{
    public const int MaxArgumentLength = 64;

    private ArgumentCondition(string argument, ComparisonOperator op, TagValue value)
    {
        Argument = argument;
        Operator = op;
        Value = value;
    }

    /// <summary>Argument name as the simulator manifest declares it, compared ordinally.</summary>
    public string Argument { get; }

    public ComparisonOperator Operator { get; }

    public TagValue Value { get; }

    public static ArgumentCondition Create(string? argument, ComparisonOperator op, TagValue? value)
    {
        if (string.IsNullOrEmpty(argument) || argument.Length > MaxArgumentLength || argument.Any(char.IsControl))
        {
            throw new InvalidInterlockRuleException(
                "appliesWhen.argument",
                $"Argument name is required and must have at most {MaxArgumentLength} characters without control characters.");
        }

        if (value is null)
        {
            throw new InvalidInterlockRuleException("appliesWhen.value", "An argument condition needs a value.");
        }

        if (!ComparisonOperators.Supports(op, value.DataType))
        {
            throw new InvalidInterlockRuleException(
                "appliesWhen.operator",
                $"The operator cannot be used with a {TagTokens.ToToken(value.DataType)} value.");
        }

        return new ArgumentCondition(argument, op, value);
    }
}
