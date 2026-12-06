using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;
using static ScadaLattice.CommandTests.Domain.Interlocks.InterlockTestData;

namespace ScadaLattice.CommandTests.Domain.Interlocks;

public class InterlockRuleTests
{
    [Fact]
    public void Create_KeepsAttributes_AndTrimsDescription()
    {
        var id = Guid.NewGuid();
        var appliesWhen = EnabledIsTrue();
        var blockWhen = InterlockCondition.TagComparison("level", ComparisonOperator.GreaterOrEqual, TagValue.Float(95));

        var rule = InterlockRule.Create(id, ProjectId, InstanceI1, SetPump, appliesWhen, blockWhen, "  Tank is full.  ");

        Assert.Equal(id, rule.Id);
        Assert.Equal(ProjectId, rule.ProjectId);
        Assert.Equal(InstanceI1, rule.InstanceId);
        Assert.Equal(SetPump, rule.CommandId);
        Assert.Same(appliesWhen, rule.AppliesWhen);
        Assert.Same(blockWhen, rule.BlockWhen);
        Assert.Equal("Tank is full.", rule.Description);
        Assert.Equal(InterlockConditionKind.TagComparison, rule.BlockWhen.Kind);
        Assert.Equal("level", rule.BlockWhen.TagKey);
        Assert.Equal(TagValue.Float(95), rule.BlockWhen.Value);
    }

    [Fact]
    public void Create_EmptyIds_AreRejected()
    {
        var block = InterlockCondition.ManualBlock(true);

        Assert.Equal("id", Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockRule.Create(Guid.Empty, ProjectId, InstanceI1, SetPump, null, block, "d")).Field);
        Assert.Equal("projectId", Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockRule.Create(Guid.NewGuid(), Guid.Empty, InstanceI1, SetPump, null, block, "d")).Field);
        Assert.Equal("instanceId", Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockRule.Create(Guid.NewGuid(), ProjectId, Guid.Empty, SetPump, null, block, "d")).Field);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("set\npump")]
    public void Create_InvalidCommandId_IsRejected(string? commandId)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(() => InterlockRule.Create(
            Guid.NewGuid(), ProjectId, InstanceI1, commandId, null, InterlockCondition.ManualBlock(true), "d"));

        Assert.Equal("commandId", exception.Field);
    }

    [Fact]
    public void Create_TooLongCommandId_IsRejected()
    {
        Assert.Throws<InvalidInterlockRuleException>(() => InterlockRule.Create(
            Guid.NewGuid(), ProjectId, InstanceI1, new string('c', InterlockRule.MaxCommandIdLength + 1), null,
            InterlockCondition.ManualBlock(true), "d"));
    }

    [Fact]
    public void Create_MissingBlockingCondition_IsRejected()
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockRule.Create(Guid.NewGuid(), ProjectId, InstanceI1, SetPump, null, null, "d"));

        Assert.Equal("blockWhen", exception.Field);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Create_MissingDescription_IsRejected(string? description)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(() => InterlockRule.Create(
            Guid.NewGuid(), ProjectId, InstanceI1, SetPump, null, InterlockCondition.ManualBlock(true), description));

        Assert.Equal("description", exception.Field);
    }

    [Fact]
    public void Create_TooLongDescription_IsRejected()
    {
        Assert.Throws<InvalidInterlockRuleException>(() => InterlockRule.Create(
            Guid.NewGuid(), ProjectId, InstanceI1, SetPump, null, InterlockCondition.ManualBlock(true),
            new string('d', InterlockRule.MaxDescriptionLength + 1)));
    }

    [Theory]
    [InlineData(ComparisonOperator.Less)]
    [InlineData(ComparisonOperator.LessOrEqual)]
    [InlineData(ComparisonOperator.Greater)]
    [InlineData(ComparisonOperator.GreaterOrEqual)]
    public void TagComparison_OrderingOperatorOnBoolean_IsRejected(ComparisonOperator op)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockCondition.TagComparison("pump.enabled", op, TagValue.Boolean(true)));

        Assert.Equal("blockWhen.operator", exception.Field);
        Assert.Equal(InvalidInterlockRuleException.ErrorCode, exception.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1level")]
    [InlineData("level value")]
    public void TagComparison_InvalidKey_IsRejected(string? key)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockCondition.TagComparison(key, ComparisonOperator.Equal, TagValue.Float(1)));

        Assert.Equal("blockWhen.tagKey", exception.Field);
    }

    [Fact]
    public void TagComparison_MissingValue_IsRejected()
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockCondition.TagComparison("level", ComparisonOperator.Equal, null));

        Assert.Equal("blockWhen.value", exception.Field);
    }

    [Fact]
    public void TagComparison_UnknownOperator_IsRejected()
    {
        Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockCondition.TagComparison("level", (ComparisonOperator)99, TagValue.Float(1)));
    }

    [Theory]
    [InlineData(ComparisonOperator.Less)]
    [InlineData(ComparisonOperator.GreaterOrEqual)]
    public void ArgumentCondition_OrderingOperatorOnBoolean_IsRejected(ComparisonOperator op)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => ArgumentCondition.Create("enabled", op, TagValue.Boolean(true)));

        Assert.Equal("appliesWhen.operator", exception.Field);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("en\tabled")]
    public void ArgumentCondition_InvalidName_IsRejected(string? argument)
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => ArgumentCondition.Create(argument, ComparisonOperator.Equal, TagValue.Boolean(true)));

        Assert.Equal("appliesWhen.argument", exception.Field);
    }

    [Fact]
    public void ArgumentCondition_MissingValue_IsRejected()
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => ArgumentCondition.Create("enabled", ComparisonOperator.Equal, null));

        Assert.Equal("appliesWhen.value", exception.Field);
    }

    [Fact]
    public void WithManualBlock_ReturnsSwitchedCopy()
    {
        var rule = ManualRule(active: false);

        var switched = rule.WithManualBlock(true);

        Assert.False(rule.BlockWhen.Active);
        Assert.True(switched.BlockWhen.Active);
        Assert.Equal(rule.Id, switched.Id);
        Assert.Equal(rule.Description, switched.Description);
    }

    [Fact]
    public void WithManualBlock_OnTagComparison_IsRejected()
    {
        var rule = LevelRule(ComparisonOperator.Greater, 95);

        Assert.Throws<InvalidInterlockRuleException>(() => rule.WithManualBlock(true));
    }

    [Fact]
    public void Exceptions_AreCommandExceptions_AndDoNotRepeatSubmittedValues()
    {
        var exception = Assert.Throws<InvalidInterlockRuleException>(
            () => InterlockCondition.TagComparison("secret-key!", ComparisonOperator.Equal, TagValue.Float(1)));

        Assert.IsAssignableFrom<CommandException>(exception);
        Assert.DoesNotContain("secret-key!", exception.Message);
    }

    [Theory]
    [InlineData("==", ComparisonOperator.Equal)]
    [InlineData("!=", ComparisonOperator.NotEqual)]
    [InlineData("<", ComparisonOperator.Less)]
    [InlineData("<=", ComparisonOperator.LessOrEqual)]
    [InlineData(">", ComparisonOperator.Greater)]
    [InlineData(">=", ComparisonOperator.GreaterOrEqual)]
    public void OperatorTokens_RoundTrip(string token, ComparisonOperator op)
    {
        Assert.True(ComparisonOperators.TryParse(token, out var parsed));
        Assert.Equal(op, parsed);
        Assert.Equal(token, ComparisonOperators.ToToken(op));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("=")]
    [InlineData("=<")]
    public void OperatorTokens_UnknownToken_IsNotParsed(string? token)
    {
        Assert.False(ComparisonOperators.TryParse(token, out _));
    }
}
