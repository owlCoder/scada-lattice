namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Reads a dataset file into rows (SC-11). The reader checks only what concerns a whole row: the timestamp,
/// the order of timestamps and the number of values. Cell values stay text; mapping them to tags and deciding
/// their quality happens later. The source stream is only read, never written.
/// </summary>
public interface IDatasetRowReader
{
    /// <summary>
    /// Reads every row of <paramref name="source"/>. <paramref name="timestampColumn"/> names the column that holds
    /// the time of each row. A file that cannot be read as a dataset fails with
    /// <see cref="Domain.Datasets.DatasetFormatException"/>.
    /// </summary>
    DatasetReadResult Read(Stream source, string timestampColumn);
}