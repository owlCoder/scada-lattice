namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// An interlock rule attribute is missing or invalid, for example an ordering operator on a boolean value or an invalid tag key.
/// <see cref="Field"/> names the attribute, for example <c>commandId</c>, <c>blockWhen.tagKey</c> or <c>appliesWhen.operator</c>.
/// Nothing was stored.
/// </summary>
public sealed class InvalidInterlockRuleException : InterlockException
{
    public const string ErrorCode = "INTERLOCK_RULE_INVALID";

    public InvalidInterlockRuleException(string field, string message)
        : base(ErrorCode, message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        Field = field;
    }

    public string Field { get; }
}
