using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Queries;

/// <summary>
/// History of the requested tags. <see cref="Readings"/> is filled for <see cref="AggregationFunction.Raw"/>,
/// <see cref="Buckets"/> for every other aggregation. <see cref="Truncated"/> is true when more raw readings
/// matched than <see cref="Limit"/>; the result is then never silently cut.
/// </summary>
public sealed record TagHistoryResult(
    TagHistoryRequest Request,
    IReadOnlyList<TagDefinition> Tags,
    IReadOnlyList<TagReading> Readings,
    IReadOnlyList<AggregatedReading> Buckets,
    int Limit,
    bool Truncated);
