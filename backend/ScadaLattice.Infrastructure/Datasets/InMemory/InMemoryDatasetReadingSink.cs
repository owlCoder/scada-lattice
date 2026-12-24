using System.Collections.Concurrent;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.Datasets.InMemory;

/// <summary>
/// Receives the readings of dataset replays and keeps the last one of every tag (SC-11). It stands in for
/// telemetry intake and history until SC-04 and SC-07 provide a sink that forwards the readings to them.
/// </summary>
/// <remarks>
/// A replay publishes from the background service while the API reads, so the readings are kept in concurrent
/// dictionaries. Only the last reading of a tag is kept, so the memory does not grow with the length of a file.
/// </remarks>
public sealed class InMemoryDatasetReadingSink : IDatasetReadingSink, IDatasetReadingView
{
    private readonly ConcurrentDictionary<(Guid ProjectId, Guid DatasetId), ConcurrentDictionary<Guid, TagReading>> _latest = new();

    public void Publish(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var source = _latest.GetOrAdd((reading.ProjectId, reading.SourceId), _ => new ConcurrentDictionary<Guid, TagReading>());
        source[reading.TagId] = reading;
    }

    public IReadOnlyList<TagReading> Latest(Guid projectId, Guid datasetId) =>
        _latest.TryGetValue((projectId, datasetId), out var source)
            ? source.Values.ToList().AsReadOnly()
            : Array.Empty<TagReading>();
}