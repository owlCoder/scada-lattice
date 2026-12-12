using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Support;

/// <summary>
/// Keeps every reading a replay publishes, in the order it published them. This stands in for telemetry intake
/// until SC-04 and SC-07 exist; the readings are compared as they are.
/// </summary>
internal sealed class RecordingReadingSink : IDatasetReadingSink
{
    private readonly List<TagReading> _readings = new();

    public IReadOnlyList<TagReading> Readings => _readings;

    public void Publish(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);

        _readings.Add(reading);
    }

    /// <summary>What a reading says, without the real moment of sending - that differs between two runs.</summary>
    public IReadOnlyList<string> Fingerprint()
    {
        return _readings
            .Select(reading => string.Join(
                '|',
                reading.TagId,
                reading.Sequence,
                reading.SimulatedAt.Ticks,
                reading.Value?.ToString() ?? "-",
                reading.Quality))
            .ToList();
    }
}
