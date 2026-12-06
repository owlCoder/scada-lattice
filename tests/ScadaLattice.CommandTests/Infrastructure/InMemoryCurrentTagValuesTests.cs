using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Commands;
using static ScadaLattice.CommandTests.Domain.Interlocks.InterlockTestData;

namespace ScadaLattice.CommandTests.Infrastructure;

public class InMemoryCurrentTagValuesTests
{
    private readonly InMemoryCurrentTagValues _values = new();

    [Fact]
    public async Task Get_ReturnsOnlyRequestedKeysThatHaveValues()
    {
        var level = new CurrentTagValue(TagValue.Float(52.5), TagQuality.Good);
        _values.Set(ProjectId, InstanceI1, "level", level);
        _values.Set(ProjectId, InstanceI1, "flow", new CurrentTagValue(TagValue.Float(1), TagQuality.Stale));

        var result = await _values.GetAsync(ProjectId, InstanceI1, new[] { "level", "missing" });

        Assert.Single(result);
        Assert.Equal(level, result["level"]);
        Assert.False(result.ContainsKey("missing"));
    }

    [Fact]
    public async Task Get_DoesNotMixInstancesOrProjects()
    {
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(10), TagQuality.Good));
        _values.Set(ProjectId, InstanceI2, "level", new CurrentTagValue(TagValue.Float(90), TagQuality.Good));

        var i1 = await _values.GetAsync(ProjectId, InstanceI1, new[] { "level" });
        var i2 = await _values.GetAsync(ProjectId, InstanceI2, new[] { "level" });
        var otherProject = await _values.GetAsync(Guid.NewGuid(), InstanceI1, new[] { "level" });

        Assert.Equal(TagValue.Float(10), i1["level"].Value);
        Assert.Equal(TagValue.Float(90), i2["level"].Value);
        Assert.Empty(otherProject);
    }

    [Fact]
    public async Task Set_ReplacesValueAndQuality()
    {
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(10), TagQuality.Good));
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(10), TagQuality.Stale));

        var result = await _values.GetAsync(ProjectId, InstanceI1, new[] { "level" });

        Assert.Equal(TagQuality.Stale, result["level"].Quality);
    }

    [Fact]
    public async Task Remove_ForgetsTheValue()
    {
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(10), TagQuality.Good));

        Assert.True(_values.Remove(ProjectId, InstanceI1, "level"));
        Assert.False(_values.Remove(ProjectId, InstanceI1, "level"));
        Assert.Empty(await _values.GetAsync(ProjectId, InstanceI1, new[] { "level" }));
    }

    [Fact]
    public async Task Keys_AreComparedOrdinally()
    {
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(10), TagQuality.Good));

        Assert.Empty(await _values.GetAsync(ProjectId, InstanceI1, new[] { "LEVEL" }));
    }

    [Fact]
    public async Task Snapshot_FeedsTheEvaluator()
    {
        var rule = LevelRule(ComparisonOperator.GreaterOrEqual, 95);
        _values.Set(ProjectId, InstanceI1, "level", new CurrentTagValue(TagValue.Float(97), TagQuality.Good));

        var tags = await _values.GetAsync(ProjectId, InstanceI1, InterlockEvaluator.RequiredTagKeys(new[] { rule }).ToList());

        Assert.Equal(InterlockReasonCodes.Active, Evaluate(new[] { rule }, tags).ReasonCode);
    }

    [Fact]
    public async Task ConcurrentWritesAndReads_DoNotFail()
    {
        var writes = Enumerable.Range(0, 200).Select(i => Task.Run(() =>
            _values.Set(ProjectId, InstanceI1, $"tag{i}", new CurrentTagValue(TagValue.Integer(i), TagQuality.Good))));
        var reads = Enumerable.Range(0, 200).Select(i => Task.Run(() =>
            _values.GetAsync(ProjectId, InstanceI1, new[] { $"tag{i}" })));

        await Task.WhenAll(writes.Concat<Task>(reads));

        var all = await _values.GetAsync(ProjectId, InstanceI1, Enumerable.Range(0, 200).Select(i => $"tag{i}").ToList());
        Assert.Equal(200, all.Count);
    }
}
