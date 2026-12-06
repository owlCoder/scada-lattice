using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// The condition under which an interlock rule blocks its command. Either a manual block (a declared prohibition of
/// operation, specification SC-06) that blocks while <see cref="Active"/> is true, or a comparison
/// <c>tag op value</c> over a tag of the same instance. Immutable.
/// </summary>
public sealed class InterlockCondition
{
    private InterlockCondition(
        InterlockConditionKind kind,
        bool active,
        string? tagKey,
        ComparisonOperator op,
        TagValue? value)
    {
        Kind = kind;
        Active = active;
        TagKey = tagKey;
        Operator = op;
        Value = value;
    }

    public InterlockConditionKind Kind { get; }

    /// <summary>For a manual block, whether the prohibition is in force. Always false for a tag comparison.</summary>
    public bool Active { get; }

    /// <summary>For a tag comparison, the tag key within the instance, for example <c>level</c>; otherwise null.</summary>
    public string? TagKey { get; }

    /// <summary>For a tag comparison, the operator; meaningless for a manual block.</summary>
    public ComparisonOperator Operator { get; }

    /// <summary>For a tag comparison, the constant the tag value is compared with; otherwise null.</summary>
    public TagValue? Value { get; }

    public static InterlockCondition ManualBlock(bool active) =>
        new(InterlockConditionKind.ManualBlock, active, null, default, null);

    /// <summary>
    /// A condition that holds when <c>currentValue(tagKey) op value</c>. The key must satisfy <see cref="TagKeyRules"/>
    /// and the operator must apply to the value type (<see cref="ComparisonOperators.Supports"/>).
    /// </summary>
    public static InterlockCondition TagComparison(string? tagKey, ComparisonOperator op, TagValue? value)
    {
        string key;
        try
        {
            key = TagKeyRules.Require(tagKey);
        }
        catch (InvalidTagKeyException exception)
        {
            throw new InvalidInterlockRuleException("blockWhen.tagKey", exception.Message);
        }

        if (value is null)
        {
            throw new InvalidInterlockRuleException("blockWhen.value", "A tag comparison needs a value.");
        }

        if (!ComparisonOperators.Supports(op, value.DataType))
        {
            throw new InvalidInterlockRuleException(
                "blockWhen.operator",
                $"The operator cannot be used with a {TagTokens.ToToken(value.DataType)} value.");
        }

        return new InterlockCondition(InterlockConditionKind.TagComparison, false, key, op, value);
    }

    /// <summary>Returns a manual block with the given state. Only a manual block can be switched.</summary>
    public InterlockCondition WithActive(bool active)
    {
        if (Kind != InterlockConditionKind.ManualBlock)
        {
            throw new InvalidInterlockRuleException("blockWhen", "Only a manual block can be switched on or off.");
        }

        return ManualBlock(active);
    }
}
