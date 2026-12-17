using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Tokens (<c>== != &lt; &lt;= &gt; &gt;=</c>) and comparison of typed values for interlock conditions.
/// There is no implicit conversion: an integer is never compared with a float, nor a number with a boolean.
/// </summary>
public static class ComparisonOperators
{
    private static readonly (ComparisonOperator Operator, string Token)[] Tokens =
    {
        (ComparisonOperator.Equal, "=="),
        (ComparisonOperator.NotEqual, "!="),
        (ComparisonOperator.Less, "<"),
        (ComparisonOperator.LessOrEqual, "<="),
        (ComparisonOperator.Greater, ">"),
        (ComparisonOperator.GreaterOrEqual, ">=")
    };

    public static string ToToken(ComparisonOperator value)
    {
        foreach (var (op, token) in Tokens)
        {
            if (op == value)
            {
                return token;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown operator.");
    }

    /// <summary>Parses a token. Returns false for an unknown token so the caller decides how to report it.</summary>
    public static bool TryParse(string? token, out ComparisonOperator value)
    {
        foreach (var (op, text) in Tokens)
        {
            if (string.Equals(text, token, StringComparison.Ordinal))
            {
                value = op;
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>Whether the operator is defined and meaningful for values of this type.</summary>
    public static bool Supports(ComparisonOperator op, TagDataType dataType) =>
        Enum.IsDefined(op)
        && (dataType != TagDataType.Boolean || op is ComparisonOperator.Equal or ComparisonOperator.NotEqual);

    /// <summary>
    /// Evaluates <c>actual op expected</c>. Returns null when the two values have different types or the operator
    /// does not apply to the type: the comparison cannot be decided, and the caller must treat it as unsafe.
    /// </summary>
    internal static bool? TryCompare(TagValue actual, ComparisonOperator op, TagValue expected)
    {
        if (actual.DataType != expected.DataType || !Supports(op, actual.DataType))
        {
            return null;
        }

        var order = actual.DataType switch
        {
            TagDataType.Float => actual.AsFloat().CompareTo(expected.AsFloat()),
            TagDataType.Integer => actual.AsInteger().CompareTo(expected.AsInteger()),
            _ => actual.AsBoolean().CompareTo(expected.AsBoolean())
        };

        return op switch
        {
            ComparisonOperator.Equal => order == 0,
            ComparisonOperator.NotEqual => order != 0,
            ComparisonOperator.Less => order < 0,
            ComparisonOperator.LessOrEqual => order <= 0,
            ComparisonOperator.Greater => order > 0,
            _ => order >= 0
        };
    }
}
