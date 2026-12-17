using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Commands;
using static ScadaLattice.CommandTests.Domain.Interlocks.InterlockTestData;

namespace ScadaLattice.CommandTests.Infrastructure;

public class InMemoryInterlockRuleRepositoryTests
{
    private readonly InMemoryInterlockRuleRepository _repository = new();

    [Fact]
    public async Task Get_Empty_ReturnsEmptyList()
    {
        Assert.Empty(await _repository.GetAsync(ProjectId, InstanceI1, SetPump));
    }

    [Fact]
    public async Task Get_ReturnsRulesOfOneCommandOfOneInstance_InInsertionOrder()
    {
        var first = ManualRule(active: true);
        var otherInstance = ManualRule(active: true, instanceId: InstanceI2);
        var otherCommand = ManualRule(active: true, commandId: "set_valve");
        var otherProject = Rule(InterlockCondition.ManualBlock(true), projectId: Guid.NewGuid());
        var second = LevelRule(ComparisonOperator.Greater, 95);

        foreach (var rule in new[] { first, otherInstance, otherCommand, otherProject, second })
        {
            await _repository.AddAsync(rule);
        }

        var rules = await _repository.GetAsync(ProjectId, InstanceI1, SetPump);

        Assert.Equal(new[] { first.Id, second.Id }, rules.Select(rule => rule.Id));
        Assert.Equal(
            new[] { otherInstance.Id },
            (await _repository.GetAsync(ProjectId, InstanceI2, SetPump)).Select(rule => rule.Id));
    }

    [Fact]
    public async Task Add_DuplicateId_IsRejected_AndKeepsTheFirstRule()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(ManualRule(active: true, id: id));

        var exception = await Assert.ThrowsAsync<DuplicateInterlockRuleException>(
            () => _repository.AddAsync(ManualRule(active: false, id: id)));

        Assert.Equal(id, exception.RuleId);
        var stored = Assert.Single(await _repository.GetAsync(ProjectId, InstanceI1, SetPump));
        Assert.True(stored.BlockWhen.Active);
    }

    [Fact]
    public async Task SetManualBlock_SwitchesTheStoredRule()
    {
        var rule = ManualRule(active: false);
        await _repository.AddAsync(rule);

        var updated = await _repository.SetManualBlockAsync(ProjectId, rule.Id, active: true);

        Assert.True(updated.BlockWhen.Active);
        var stored = Assert.Single(await _repository.GetAsync(ProjectId, InstanceI1, SetPump));
        Assert.True(stored.BlockWhen.Active);
        Assert.True(Evaluate(new[] { stored }).IsBlocked);

        await _repository.SetManualBlockAsync(ProjectId, rule.Id, active: false);
        Assert.True(Evaluate(await _repository.GetAsync(ProjectId, InstanceI1, SetPump)).IsAllowed);
    }

    [Fact]
    public async Task SetManualBlock_KeepsTheEvaluationOrder()
    {
        var first = ManualRule(active: false);
        var second = ManualRule(active: true);
        await _repository.AddAsync(first);
        await _repository.AddAsync(second);

        await _repository.SetManualBlockAsync(ProjectId, first.Id, active: true);

        var rules = await _repository.GetAsync(ProjectId, InstanceI1, SetPump);
        Assert.Equal(new[] { first.Id, second.Id }, rules.Select(rule => rule.Id));
        Assert.Equal(first.Id, Evaluate(rules).RuleId);
    }

    [Fact]
    public async Task SetManualBlock_UnknownRule_IsNotFound()
    {
        await Assert.ThrowsAsync<InterlockRuleNotFoundException>(
            () => _repository.SetManualBlockAsync(ProjectId, Guid.NewGuid(), active: true));
    }

    [Fact]
    public async Task SetManualBlock_RuleOfAnotherProject_IsNotFound_AndUnchanged()
    {
        var rule = ManualRule(active: false);
        await _repository.AddAsync(rule);

        await Assert.ThrowsAsync<InterlockRuleNotFoundException>(
            () => _repository.SetManualBlockAsync(Guid.NewGuid(), rule.Id, active: true));

        Assert.False(Assert.Single(await _repository.GetAsync(ProjectId, InstanceI1, SetPump)).BlockWhen.Active);
    }

    [Fact]
    public async Task SetManualBlock_OnTagComparisonRule_IsRejected()
    {
        var rule = LevelRule(ComparisonOperator.Greater, 95);
        await _repository.AddAsync(rule);

        await Assert.ThrowsAsync<InvalidInterlockRuleException>(
            () => _repository.SetManualBlockAsync(ProjectId, rule.Id, active: true));
    }

    [Fact]
    public async Task EmptyIdentifiers_AreRejected()
    {
        await Assert.ThrowsAsync<InvalidInterlockRuleException>(() => _repository.GetAsync(Guid.Empty, InstanceI1, SetPump));
        await Assert.ThrowsAsync<InvalidInterlockRuleException>(() => _repository.GetAsync(ProjectId, Guid.Empty, SetPump));
        await Assert.ThrowsAsync<InvalidInterlockRuleException>(() => _repository.GetAsync(ProjectId, InstanceI1, ""));
        await Assert.ThrowsAsync<InvalidInterlockRuleException>(
            () => _repository.SetManualBlockAsync(ProjectId, Guid.Empty, active: true));
    }

    [Fact]
    public async Task ConcurrentAddsAndSwitches_LoseNothing()
    {
        var manual = ManualRule(active: false);
        await _repository.AddAsync(manual);

        var adds = Enumerable.Range(0, 200)
            .Select(_ => Task.Run(() => _repository.AddAsync(
                Rule(InterlockCondition.TagComparison("level", ComparisonOperator.Greater, TagValue.Float(95))))));
        var switches = Enumerable.Range(0, 200)
            .Select(i => Task.Run(() => _repository.SetManualBlockAsync(ProjectId, manual.Id, i % 2 == 0)));

        await Task.WhenAll(adds.Concat(switches));

        var rules = await _repository.GetAsync(ProjectId, InstanceI1, SetPump);
        Assert.Equal(201, rules.Count);
        Assert.Equal(manual.Id, rules[0].Id);
    }
}
