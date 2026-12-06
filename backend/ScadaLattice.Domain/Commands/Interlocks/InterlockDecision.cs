namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Outcome of <see cref="InterlockEvaluator"/>: the command is allowed, or blocked by one rule with a reason code from
/// <see cref="InterlockReasonCodes"/> and the rule description for the GUI and the audit log.
/// </summary>
public sealed class InterlockDecision
{
    public static readonly InterlockDecision Allowed = new(false, null, null, null);

    private InterlockDecision(bool isBlocked, Guid? ruleId, string? description, string? reasonCode)
    {
        IsBlocked = isBlocked;
        RuleId = ruleId;
        Description = description;
        ReasonCode = reasonCode;
    }

    public bool IsBlocked { get; }

    public bool IsAllowed => !IsBlocked;

    /// <summary>The rule that blocked the command, otherwise null.</summary>
    public Guid? RuleId { get; }

    /// <summary>Description of the blocking rule, otherwise null.</summary>
    public string? Description { get; }

    /// <summary><see cref="InterlockReasonCodes.Active"/> or <see cref="InterlockReasonCodes.Unverifiable"/>, otherwise null.</summary>
    public string? ReasonCode { get; }

    internal static InterlockDecision Blocked(InterlockRule rule, string reasonCode) =>
        new(true, rule.Id, rule.Description, reasonCode);
}
