namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// The interlock rule does not exist in the project. Also used when the rule belongs to another project,
/// so that no foreign data is revealed.
/// </summary>
public sealed class InterlockRuleNotFoundException : InterlockException
{
    public const string ErrorCode = "INTERLOCK_RULE_NOT_FOUND";

    public InterlockRuleNotFoundException(Guid projectId, Guid ruleId)
        : base(ErrorCode, "Interlock rule was not found.")
    {
        ProjectId = projectId;
        RuleId = ruleId;
    }

    public Guid ProjectId { get; }

    public Guid RuleId { get; }
}
