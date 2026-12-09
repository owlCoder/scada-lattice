using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Application.Historian.Ingest;
/// <summary>
/// Telemetry of one source at one point in time, for example the result of one simulation step
/// Every sample shares the sequence number and the simulation time of the batch.
/// </summary>
/// <param name="ProjectId">Project the source belongs to.</param>
/// <param name="SourceId">Simulator instance id, or dataset id for CSV replay.</param>
/// <param name="Sequence">Sequence number sent by the source; together with the tag it identifies a reading.</param>
/// <param name="SimulatedAt">Simulation time of the samples (<c>simulatedAtSeconds</c>).</param>
/// <param name="Samples">One sample per tag.</param>
public sealed record TelemetryBatch(
    Guid ProjectId,
    Guid SourceId,
    long Sequence,
    TimeSpan SimulatedAt,
    IReadOnlyList<TelemetrySample> Samples)
{
    /// <summary>Builds a batch from the samples one <see cref="ISimulatorModel.Step"/> call returned. Their quality is GOOD.</summary>
    public static TelemetryBatch FromStep(
        Guid projectId,
        Guid instanceId,
        long sequence,
        TimeSpan simulatedAt,
        IReadOnlyList<TagSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var converted = samples.Select(sample => new TelemetrySample(sample.TagId, sample.Value)).ToArray();
        return new TelemetryBatch(projectId, instanceId, sequence, simulatedAt, converted);
    }
}

/// <summary>
/// The value of one tag in a <see cref="TelemetryBatch"/>, addressed by its manifest key (for example <c>level</c>).
/// A sample without a value must be <see cref="TagQuality.Bad"/>; otherwise intake stores it as BAD.
/// </summary>
public sealed record TelemetrySample(string TagKey, SimulatorValue? Value, TagQuality Quality = TagQuality.Good);

