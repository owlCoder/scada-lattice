using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Decides whether interlock rules allow a command. A pure function: no database, network or clock; the caller
/// loads the rules and a snapshot of current tag values first (<see cref="RequiredTagKeys"/> lists the keys).
/// </summary>
/// <remarks>
/// Rules are checked in the given order and the first rule that blocks is the reason. Rules of another project,
/// instance or command are ignored, so a rule for instance I1 never affects I2. The safe state is to forbid:
/// a tag that is missing or not GOOD, a value of another type than the rule, or a missing argument that the rule's
/// argument condition needs, blocks the command instead of letting it through.
/// </remarks>
public static class InterlockEvaluator
{
    public static InterlockDecision Evaluate(
        IEnumerable<InterlockRule> rules,
        Guid projectId,
        Guid instanceId,
        string commandId,
        IReadOnlyDictionary<string, TagValue> args,
        IReadOnlyDictionary<string, CurrentTagValue> tags)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(commandId);
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(tags);

        foreach (var rule in rules)
        {
            ArgumentNullException.ThrowIfNull(rule, nameof(rules));

            if (rule.ProjectId != projectId
                || rule.InstanceId != instanceId
                || !string.Equals(rule.CommandId, commandId, StringComparison.Ordinal))
            {
                continue;
            }

            var reason = Check(rule, args, tags);
            if (reason is not null)
            {
                return InterlockDecision.Blocked(rule, reason);
            }
        }

        return InterlockDecision.Allowed;
    }

    /// <summary>The distinct tag keys the rules compare, in ordinal order, so the caller can load exactly these values.</summary>
    public static IReadOnlyList<string> RequiredTagKeys(IEnumerable<InterlockRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        return rules
            .Select(rule => rule.BlockWhen.TagKey)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly();
    }

    /// <summary>Returns the reason code when the rule blocks, or null when it does not.</summary>
    private static string? Check(
        InterlockRule rule,
        IReadOnlyDictionary<string, TagValue> args,
        IReadOnlyDictionary<string, CurrentTagValue> tags)
    {
        if (rule.AppliesWhen is { } appliesWhen
            && args.TryGetValue(appliesWhen.Argument, out var argument)
            && argument is not null)
        {
            var applies = ComparisonOperators.TryCompare(argument, appliesWhen.Operator, appliesWhen.Value);
            if (applies is null)
            {
                return InterlockReasonCodes.Unverifiable;
            }

            if (applies == false)
            {
                return null;
            }
        }

        // A missing argument falls through: the rule cannot be shown not to apply, so it applies.
        var blockWhen = rule.BlockWhen;
        if (blockWhen.Kind == InterlockConditionKind.ManualBlock)
        {
            return blockWhen.Active ? InterlockReasonCodes.Active : null;
        }

        if (!tags.TryGetValue(blockWhen.TagKey!, out var current) || current is null || !current.IsTrusted)
        {
            return InterlockReasonCodes.Unverifiable;
        }

        return ComparisonOperators.TryCompare(current.Value!, blockWhen.Operator, blockWhen.Value!) switch
        {
            null => InterlockReasonCodes.Unverifiable,
            true => InterlockReasonCodes.Active,
            false => null
        };
    }
}
