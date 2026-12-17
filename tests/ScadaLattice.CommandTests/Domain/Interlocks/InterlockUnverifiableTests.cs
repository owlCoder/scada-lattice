using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;
using static ScadaLattice.CommandTests.Domain.Interlocks.InterlockTestData;

namespace ScadaLattice.CommandTests.Domain.Interlocks;

/// <summary>A command is blocked when a value an interlock needs cannot be trusted: the safe state is to forbid.</summary>
public class InterlockUnverifiableTests
{
    // The rule blocks at level >= 95; level 50 would allow the command if it could be trusted.
    private static readonly InterlockRule HighLevel = LevelRule(ComparisonOperator.GreaterOrEqual, 95);

    [Theory]
    [InlineData(TagQuality.Stale)]
    [InlineData(TagQuality.Bad)]
    [InlineData(TagQuality.Uncertain)]
    public void TagNotGood_Blocks_AsUnverifiable(TagQuality quality)
    {
        var decision = Evaluate(new[] { HighLevel }, Tags(("level", TagValue.Float(50), quality)));

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
        Assert.Equal(HighLevel.Id, decision.RuleId);
        Assert.Equal(HighLevel.Description, decision.Description);
    }

    [Fact]
    public void TagMissing_Blocks_AsUnverifiable()
    {
        var decision = Evaluate(new[] { HighLevel }, Tags(("flow", TagValue.Float(1), TagQuality.Good)));

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void BadTagWithoutValue_Blocks_AsUnverifiable()
    {
        var decision = Evaluate(new[] { HighLevel }, Tags(("level", null, TagQuality.Bad)));

        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void GoodTagWithoutValue_Blocks_AsUnverifiable()
    {
        var decision = Evaluate(new[] { HighLevel }, Tags(("level", null, TagQuality.Good)));

        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void TagKey_IsComparedOrdinally()
    {
        var decision = Evaluate(new[] { HighLevel }, Tags(("LEVEL", TagValue.Float(50), TagQuality.Good)));

        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void GoodTag_IsTrusted()
    {
        Assert.True(Evaluate(new[] { HighLevel }, GoodLevel(50)).IsAllowed);
    }

    [Theory]
    [InlineData(TagDataType.Integer)]
    [InlineData(TagDataType.Boolean)]
    public void TagOfAnotherTypeThanTheRule_Blocks_AsUnverifiable(TagDataType arrivedType)
    {
        // The rule compares a float; the value arrives as another type. There is no implicit conversion.
        var arrived = arrivedType == TagDataType.Integer ? TagValue.Integer(50) : TagValue.Boolean(false);

        var decision = Evaluate(new[] { HighLevel }, Tags(("level", arrived, TagQuality.Good)));

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void ArgumentOfAnotherTypeThanTheCondition_Blocks_AsUnverifiable()
    {
        var rule = Rule(InterlockCondition.ManualBlock(false), EnabledIsTrue());
        var args = new Dictionary<string, TagValue> { ["enabled"] = TagValue.Integer(1) };

        var decision = Evaluate(new[] { rule }, args: args);

        Assert.True(decision.IsBlocked);
        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Fact]
    public void UntrustedTag_OnlyMattersWhenTheRuleApplies()
    {
        var rule = LevelRule(ComparisonOperator.GreaterOrEqual, 95, EnabledIsTrue());
        var staleLevel = Tags(("level", TagValue.Float(50), TagQuality.Stale));

        Assert.Equal(InterlockReasonCodes.Unverifiable, Evaluate(new[] { rule }, staleLevel, Args(enabled: true)).ReasonCode);
        Assert.True(Evaluate(new[] { rule }, staleLevel, Args(enabled: false)).IsAllowed);
    }

    [Fact]
    public void UnverifiableRuleBeforeActiveRule_IsTheReason()
    {
        var manual = ManualRule(active: true);
        var stale = Tags(("level", TagValue.Float(50), TagQuality.Stale));

        var decision = Evaluate(new[] { HighLevel, manual }, stale);

        Assert.Equal(HighLevel.Id, decision.RuleId);
        Assert.Equal(InterlockReasonCodes.Unverifiable, decision.ReasonCode);
    }

    [Theory]
    [InlineData(TagQuality.Good, true)]
    [InlineData(TagQuality.Uncertain, false)]
    [InlineData(TagQuality.Bad, false)]
    [InlineData(TagQuality.Stale, false)]
    public void CurrentTagValue_IsTrustedOnlyWhenGood(TagQuality quality, bool trusted)
    {
        Assert.Equal(trusted, new CurrentTagValue(TagValue.Float(1), quality).IsTrusted);
    }
}
