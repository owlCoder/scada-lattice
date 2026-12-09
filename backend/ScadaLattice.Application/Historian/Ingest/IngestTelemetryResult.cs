using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Ingest;
/// <summary>
/// Outcome of one <see cref="TelemetryBatch"/>. Every sample is either queued for storage or listed as rejected,
/// so no sample disappears without a trace (SC-07).
/// </summary>
/// <param name="Queued">Samples queued for storage, including those stored as BAD.</param>
/// <param name="StoredAsBad">Queued samples whose quality intake lowered to BAD (wrong type, out of range, no value).</param>
/// <param name="Rejected">Samples that were not stored, with the reason.</param>
public sealed record IngestTelemetryResult(int Queued, int StoredAsBad, IReadOnlyList<TelemetryRejection> Rejected);

/// <summary>A sample that was not stored. <see cref="Reason"/> is a stable code such as <c>UNKNOWN_TAG</c>.</summary>
public sealed record TelemetryRejection(string TagKey, string Reason);
