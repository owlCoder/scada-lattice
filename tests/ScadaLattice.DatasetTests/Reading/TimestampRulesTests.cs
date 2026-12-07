using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Reading;

public sealed class TimestampRulesTests
{
    [Theory]
    [InlineData("2026-01-01T10:00:00Z", "2026-01-01T10:00:00.0000000+00:00")]
    [InlineData("2026-01-01T10:00:01.250Z", "2026-01-01T10:00:01.2500000+00:00")]
    [InlineData("2026-01-01T11:00:00+01:00", "2026-01-01T10:00:00.0000000+00:00")]
    [InlineData("2026-01-01 10:00:00", "2026-01-01T10:00:00.0000000+00:00")]
    [InlineData("2026-01-01T10:00:00", "2026-01-01T10:00:00.0000000+00:00")]
    public void ValidTimestamp_IsReadAsUtc(string text, string expected)
    {
        Assert.True(TimestampRules.TryParse(text, out var timestamp));
        Assert.Equal(TimeSpan.Zero, timestamp.Offset);
        Assert.Equal(expected, timestamp.ToString("o"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("2026-01-01T1O:00:01Z")]
    [InlineData("2026-13-01T10:00:00Z")]
    [InlineData("01/01/2026 10:00:00")]
    [InlineData("abc")]
    public void InvalidTimestamp_IsRejected(string? text)
    {
        Assert.False(TimestampRules.TryParse(text, out _));
    }
}