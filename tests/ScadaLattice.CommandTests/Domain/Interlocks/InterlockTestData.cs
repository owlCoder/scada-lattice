using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.CommandTests.Domain.Interlocks;

/// <summary>Shared identifiers and builders for interlock tests.</summary>
internal static class InterlockTestData
{
    public static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid InstanceI1 = Guid.Parse("22222222-2222-2222-2222-222222222221");
    public static readonly Guid InstanceI2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public const string SetPump = "set_pump";

    public static InterlockRule Rule(
        InterlockCondition blockWhen,
        ArgumentCondition? appliesWhen = null,
        Guid? id = null,
        Guid? projectId = null,
        Guid? instanceId = null,
        string commandId = SetPump,
        string description = "Rule description.") =>
        InterlockRule.Create(
            id ?? Guid.NewGuid(),
            projectId ?? ProjectId,
            instanceId ?? InstanceI1,
            commandId,
            appliesWhen,
            blockWhen,
            description);

    public static InterlockRule ManualRule(bool active, Guid? id = null, Guid? instanceId = null, string commandId = SetPump) =>
        Rule(InterlockCondition.ManualBlock(active), id: id, instanceId: instanceId, commandId: commandId,
            description: "Declared prohibition of operation.");

    public static InterlockRule LevelRule(ComparisonOperator op, double limit, ArgumentCondition? appliesWhen = null, Guid? id = null) =>
        Rule(InterlockCondition.TagComparison("level", op, TagValue.Float(limit)), appliesWhen, id,
            description: "Level is outside the allowed range.");

    public static ArgumentCondition EnabledIsTrue() =>
        ArgumentCondition.Create("enabled", ComparisonOperator.Equal, TagValue.Boolean(true));

    public static Dictionary<string, TagValue> Args(bool enabled) => new() { ["enabled"] = TagValue.Boolean(enabled) };

    public static Dictionary<string, CurrentTagValue> Tags(params (string Key, TagValue? Value, TagQuality Quality)[] tags) =>
        tags.ToDictionary(tag => tag.Key, tag => new CurrentTagValue(tag.Value, tag.Quality), StringComparer.Ordinal);

    public static Dictionary<string, CurrentTagValue> GoodLevel(double level) =>
        Tags(("level", TagValue.Float(level), TagQuality.Good));

    public static InterlockDecision Evaluate(
        IEnumerable<InterlockRule> rules,
        IReadOnlyDictionary<string, CurrentTagValue>? tags = null,
        IReadOnlyDictionary<string, TagValue>? args = null,
        Guid? instanceId = null,
        string commandId = SetPump) =>
        InterlockEvaluator.Evaluate(
            rules,
            ProjectId,
            instanceId ?? InstanceI1,
            commandId,
            args ?? Args(true),
            tags ?? new Dictionary<string, CurrentTagValue>());
}
