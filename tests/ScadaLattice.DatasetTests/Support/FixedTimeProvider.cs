namespace ScadaLattice.DatasetTests.Support;

/// <summary>A clock that always shows the same time, so results that carry a time can be checked exactly.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}
