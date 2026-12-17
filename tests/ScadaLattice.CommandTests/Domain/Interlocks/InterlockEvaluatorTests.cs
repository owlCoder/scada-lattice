using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;
using static ScadaLattice.CommandTests.Domain.Interlocks.InterlockTestData;

namespace ScadaLattice.CommandTests.Domain.Interlocks;

public class InterlockEvaluatorTests
{
    [Fact]
    public void NoRules_Allows()
    {
        var decision = Evaluate(Array.Empty<InterlockRule>());

        Assert.True(decision.IsAllowed);
        Assert.False(decision.IsBlocked);
        Assert.Null(decision.RuleId);
        Assert.Null(decision.ReasonCode);
        Assert.Null(decision.Description);
    }

    [Fact]
    public void ActiveManualBlock_Blocks_WithRuleAndDescription()
    {
        var rule = ManualRule(active: true);

        var decision = Evaluate(new[] { rule });

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Active, decision.ReasonCode);
        Assert.Equal(rule.Id, decision.RuleId);
        Assert.Equal("Declared prohibition of operation.", decision.Description);
    }

    [Fact]
    public void InactiveManualBlock_Allows_WithoutAnyTags()
    {
        Assert.True(Evaluate(new[] { ManualRule(active: false) }).IsAllowed);
    }

    [Theory]
    [InlineData(ComparisonOperator.Equal, 50.0, 50.0, true)]
    [InlineData(ComparisonOperator.Equal, 50.0, 50.5, false)]
    [InlineData(ComparisonOperator.NotEqual, 50.0, 50.5, true)]
    [InlineData(ComparisonOperator.NotEqual, 50.0, 50.0, false)]
    [InlineData(ComparisonOperator.Less, 10.0, 9.9, true)]
    [InlineData(ComparisonOperator.Less, 10.0, 10.0, false)]
    [InlineData(ComparisonOperator.LessOrEqual, 10.0, 10.0, true)]
    [InlineData(ComparisonOperator.LessOrEqual, 10.0, 10.1, false)]
    [InlineData(ComparisonOperator.Greater, 95.0, 95.1, true)]
    [InlineData(ComparisonOperator.Greater, 95.0, 95.0, false)]
    [InlineData(ComparisonOperator.GreaterOrEqual, 95.0, 95.0, true)]
    [InlineData(ComparisonOperator.GreaterOrEqual, 95.0, 94.9, false)]
    public void FloatComparison_EachOperator(ComparisonOperator op, double limit, double level, bool blocks)
    {
        var decision = Evaluate(new[] { LevelRule(op, limit) }, GoodLevel(level));

        Assert.Equal(blocks, decision.IsBlocked);
        Assert.Equal(blocks ? InterlockReasonCodes.Active : null, decision.ReasonCode);
    }

    [Theory]
    [InlineData(ComparisonOperator.Equal, 3, 3, true)]
    [InlineData(ComparisonOperator.Equal, 3, 4, false)]
    [InlineData(ComparisonOperator.NotEqual, 3, 4, true)]
    [InlineData(ComparisonOperator.NotEqual, 3, 3, false)]
    [InlineData(ComparisonOperator.Less, 3, 2, true)]
    [InlineData(ComparisonOperator.Less, 3, 3, false)]
    [InlineData(ComparisonOperator.LessOrEqual, 3, 3, true)]
    [InlineData(ComparisonOperator.LessOrEqual, 3, 4, false)]
    [InlineData(ComparisonOperator.Greater, 3, 4, true)]
    [InlineData(ComparisonOperator.Greater, 3, 3, false)]
    [InlineData(ComparisonOperator.GreaterOrEqual, 3, 3, true)]
    [InlineData(ComparisonOperator.GreaterOrEqual, 3, 2, false)]
    public void IntegerComparison_EachOperator(ComparisonOperator op, long limit, long mode, bool blocks)
    {
        var rule = Rule(InterlockCondition.TagComparison("mode", op, TagValue.Integer(limit)));

        var decision = Evaluate(new[] { rule }, Tags(("mode", TagValue.Integer(mode), TagQuality.Good)));

        Assert.Equal(blocks, decision.IsBlocked);
    }

    [Theory]
    [InlineData(ComparisonOperator.Equal, true, true, true)]
    [InlineData(ComparisonOperator.Equal, true, false, false)]
    [InlineData(ComparisonOperator.NotEqual, true, false, true)]
    [InlineData(ComparisonOperator.NotEqual, true, true, false)]
    public void BooleanComparison_EqualityOperators(ComparisonOperator op, bool expected, bool actual, bool blocks)
    {
        var rule = Rule(InterlockCondition.TagComparison("valve.open", op, TagValue.Boolean(expected)));

        var decision = Evaluate(new[] { rule }, Tags(("valve.open", TagValue.Boolean(actual), TagQuality.Good)));

        Assert.Equal(blocks, decision.IsBlocked);
    }

    [Fact]
    public void ArgumentCondition_Met_RuleApplies()
    {
        var rule = LevelRule(ComparisonOperator.GreaterOrEqual, 95, EnabledIsTrue());

        var decision = Evaluate(new[] { rule }, GoodLevel(97), Args(enabled: true));

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Active, decision.ReasonCode);
    }

    [Fact]
    public void ArgumentCondition_NotMet_StoppingThePumpIsNotBlocked()
    {
        var rule = LevelRule(ComparisonOperator.GreaterOrEqual, 95, EnabledIsTrue());

        var decision = Evaluate(new[] { rule }, GoodLevel(97), Args(enabled: false));

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void ArgumentCondition_NotMet_DoesNotNeedTheTag()
    {
        var rule = LevelRule(ComparisonOperator.GreaterOrEqual, 95, EnabledIsTrue());

        var decision = Evaluate(new[] { rule }, new Dictionary<string, CurrentTagValue>(), Args(enabled: false));

        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public void ArgumentCondition_ArgumentMissing_RuleApplies()
    {
        var rule = Rule(InterlockCondition.ManualBlock(true), EnabledIsTrue());

        var decision = Evaluate(new[] { rule }, args: new Dictionary<string, TagValue>());

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Active, decision.ReasonCode);
    }

    [Fact]
    public void ArgumentCondition_NumericArgument()
    {
        var appliesWhen = ArgumentCondition.Create("speed", ComparisonOperator.Greater, TagValue.Float(50));
        var rule = Rule(InterlockCondition.ManualBlock(true), appliesWhen);

        Assert.True(Evaluate(new[] { rule }, args: new Dictionary<string, TagValue> { ["speed"] = TagValue.Float(80) }).IsBlocked);
        Assert.True(Evaluate(new[] { rule }, args: new Dictionary<string, TagValue> { ["speed"] = TagValue.Float(20) }).IsAllowed);
    }

    [Fact]
    public void RuleForInstanceI1_DoesNotAffectI2()
    {
        var rules = new[] { ManualRule(active: true, instanceId: InstanceI1) };

        Assert.True(Evaluate(rules, instanceId: InstanceI1).IsBlocked);
        Assert.True(Evaluate(rules, instanceId: InstanceI2).IsAllowed);
    }

    [Fact]
    public void RuleOfAnotherProject_IsIgnored()
    {
        var rule = Rule(InterlockCondition.ManualBlock(true), projectId: Guid.NewGuid());

        Assert.True(Evaluate(new[] { rule }).IsAllowed);
    }

    [Fact]
    public void RuleForAnotherCommand_IsIgnored()
    {
        var rules = new[] { ManualRule(active: true, commandId: "set_valve") };

        Assert.True(Evaluate(rules, commandId: SetPump).IsAllowed);
        Assert.True(Evaluate(rules, commandId: "set_valve").IsBlocked);
    }

    [Fact]
    public void CommandId_IsComparedOrdinally()
    {
        var rules = new[] { ManualRule(active: true, commandId: "set_pump") };

        Assert.True(Evaluate(rules, commandId: "SET_PUMP").IsAllowed);
    }

    [Fact]
    public void SeveralRules_FirstBlockingRuleIsTheReason()
    {
        var notBlocking = LevelRule(ComparisonOperator.Less, 5);
        var firstBlocking = LevelRule(ComparisonOperator.GreaterOrEqual, 95);
        var secondBlocking = ManualRule(active: true);

        var decision = Evaluate(new[] { notBlocking, firstBlocking, secondBlocking }, GoodLevel(97));

        Assert.True(decision.IsBlocked);
        Assert.Equal(firstBlocking.Id, decision.RuleId);
        Assert.Equal("Level is outside the allowed range.", decision.Description);
    }

    [Fact]
    public void SeveralRules_OrderDecidesTheReason()
    {
        var manual = ManualRule(active: true);
        var level = LevelRule(ComparisonOperator.GreaterOrEqual, 95);

        Assert.Equal(manual.Id, Evaluate(new[] { manual, level }, GoodLevel(97)).RuleId);
        Assert.Equal(level.Id, Evaluate(new[] { level, manual }, GoodLevel(97)).RuleId);
    }

    [Fact]
    public void SeveralRules_NoneBlocking_Allows()
    {
        var rules = new[] { ManualRule(active: false), LevelRule(ComparisonOperator.GreaterOrEqual, 95) };

        Assert.True(Evaluate(rules, GoodLevel(50)).IsAllowed);
    }

    [Fact]
    public void RequiredTagKeys_AreDistinctAndOrdered()
    {
        var rules = new[]
        {
            Rule(InterlockCondition.TagComparison("level", ComparisonOperator.Greater, TagValue.Float(95))),
            ManualRule(active: true),
            Rule(InterlockCondition.TagComparison("flow", ComparisonOperator.Less, TagValue.Float(1))),
            Rule(InterlockCondition.TagComparison("level", ComparisonOperator.Less, TagValue.Float(5)))
        };

        Assert.Equal(new[] { "flow", "level" }, InterlockEvaluator.RequiredTagKeys(rules));
    }

    [Fact]
    public void Evaluate_DoesNotChangeItsInputs()
    {
        var rule = ManualRule(active: true);
        var args = Args(true);
        var tags = GoodLevel(50);

        Evaluate(new[] { rule }, tags, args);

        Assert.True(rule.BlockWhen.Active);
        Assert.Single(args);
        Assert.Single(tags);
    }
}
