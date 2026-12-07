using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The value of one mapped column in one row after conversion: a typed value with its quality.
/// <see cref="Value"/> is null only when <see cref="Quality"/> is BAD, for example a missing cell.
/// </summary>
public sealed record DatasetSample(
    long RowNumber,
    DateTimeOffset Timestamp,
    string TagKey,
    TagValue? Value,
    TagQuality Quality);