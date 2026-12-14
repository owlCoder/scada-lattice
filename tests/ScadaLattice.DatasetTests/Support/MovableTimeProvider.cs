namespace ScadaLattice.DatasetTests.Support;

/// <summary>
/// A clock the test moves by hand. A replay is driven by ticks rather than by waiting, so moving this clock is
/// what makes time pass for it - and two runs over the same moves see exactly the same readings.
/// </summary>
internal sealed class MovableTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan amount) => _now = _now.Add(amount);

    public void AdvanceSeconds(double seconds) => Advance(TimeSpan.FromSeconds(seconds));
}
