using ScadaLattice.Domain.Datasets;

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

    /// <summary>
    /// Reads the rows of <paramref name="source"/> one at a time, for a caller that plays a file back rather than
    /// importing it and must not hold all of it at once. The rows are the rows <see cref="Read"/> returns, in the
    /// same order and by the same rules; a row that cannot be used is skipped silently, because the import has
    /// already reported it as a <see cref="Domain.Datasets.RowIssue"/> and a replay can do nothing about it.
    /// </summary>
    /// <remarks>
    /// The file is opened and its header checked when the enumeration begins, not when this is called, so a file
    /// that is not a dataset fails with <see cref="Domain.Datasets.DatasetFormatException"/> on the first row
    /// asked for. A caller that stops early reads no further: that is the point of reading this way.
    /// </remarks>
    IEnumerable<DatasetRow> ReadRows(Stream source, string timestampColumn);
}