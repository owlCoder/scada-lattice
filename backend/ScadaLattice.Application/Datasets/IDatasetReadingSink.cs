using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Receives the readings a dataset replay produces. Until telemetry intake and history (SC-07) exist,
/// tests use an in-memory list; later an adapter forwards the readings to them.
/// </summary>
public interface IDatasetReadingSink
{
    void Publish(TagReading reading);
}