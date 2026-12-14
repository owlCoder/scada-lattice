using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Replay;

public sealed class ReplaySpeedTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(60)]
    public void DeclaredSpeeds_AreTheOnlyOnesAllowed(int factor)
    {
        Assert.Equal(factor, ReplaySpeed.Of(factor).Factor);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(-10)]
    [InlineData(600)]
    public void AnyOtherSpeed_IsRefused(int factor)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ReplaySpeed.Of(factor));
    }

    // The same factor is the same speed, so two replays can be compared by it.
    [Fact]
    public void TheSameFactor_IsTheSameSpeed()
    {
        Assert.Same(ReplaySpeed.TenTimes, ReplaySpeed.Of(10));
        Assert.Equal(ReplaySpeed.Real, ReplaySpeed.Of(1));
    }
}
