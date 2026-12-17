namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>An interlock rule with the same id already exists. Nothing was written.</summary>
public sealed class DuplicateInterlockRuleException : InterlockException
{
    public const string ErrorCode = "DUPLICATE_INTERLOCK_RULE";

    public DuplicateInterlockRuleException(Guid ruleId)
        : base(ErrorCode, "An interlock rule with this id already exists.")
    {
        RuleId = ruleId;
    }

    public Guid RuleId { get; }
}
