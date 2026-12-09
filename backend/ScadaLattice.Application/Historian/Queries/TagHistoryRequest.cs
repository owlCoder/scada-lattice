using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Domain.Tags;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Queries;
/// <summary>
/// A history request (GET /api/v1/tags/history). An empty <see cref="TagIds"/> means every tag of the project,
/// or of <see cref="InstanceId"/> when it is given. Both time ranges are inclusive and may be combined.
/// </summary>
public sealed record TagHistoryRequest(
    Guid ProjectId,
    Guid? InstanceId,
    IReadOnlyList<Guid> TagIds,
    HistoryTimeField TimeField = HistoryTimeField.SimulatedAt,
    DateTimeOffset? ReceivedFrom = null,
    DateTimeOffset? ReceivedTo = null,
    TimeSpan? SimulatedFrom = null,
    TimeSpan? SimulatedTo = null,
    AggregationFunction Aggregation = AggregationFunction.Raw,
    TimeSpan? BucketSize = null,
    int? Limit = null);

