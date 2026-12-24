using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// The last reading of every tag of a dataset, as its replay published them (SC-11). It lets the API show a
/// dataset as a source of telemetry until telemetry intake and history (SC-04, SC-07) receive the readings.
/// </summary>
public interface IDatasetReadingView
{
    /// <summary>The last reading of each tag of the dataset, or an empty list before the first one.</summary>
    IReadOnlyList<TagReading> Latest(Guid projectId, Guid datasetId);
}