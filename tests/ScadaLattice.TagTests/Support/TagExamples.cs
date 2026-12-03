using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Support;

/// <summary>
/// Shared SC-04 examples: the tank tags from the specification (level, flow, pump.enabled) and fixed identifiers.
/// Every argument is optional, so a test states only what matters to it.
/// </summary>
internal static class TagExamples
{
    public const string LevelKey = "level";
    public const string FlowKey = "flow";
    public const string PumpEnabledKey = "pump.enabled";

    /// <summary>Key of the pump tag as the SC-02 tank manifest declares it.</summary>
    public const string PumpEnabledManifestKey = "pump_enabled";

    public static readonly Guid ProjectId = Guid.Parse("6f1c2b7e-0000-4000-8000-000000000001");
    public static readonly Guid OtherProjectId = Guid.Parse("6f1c2b7e-0000-4000-8000-000000000002");

    /// <summary>Simulator instance "tank-01".</summary>
    public static readonly Guid InstanceA = Guid.Parse("a1a1a1a1-0000-4000-8000-00000000000a");

    /// <summary>Second instance of the same tank model (AT-SC-01).</summary>
    public static readonly Guid InstanceB = Guid.Parse("b2b2b2b2-0000-4000-8000-00000000000b");

    /// <summary>Imported CSV dataset with timestamp, level and flow columns (SC-11).</summary>
    public static readonly Guid CsvDataset = Guid.Parse("c3c3c3c3-0000-4000-8000-00000000000c");

    public static readonly DateTimeOffset ReceivedAt = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Tank level: float, %, 0 to 100, read-only.</summary>
    public static TagDefinition Level(
        Guid? projectId = null,
        Guid? sourceId = null,
        TagSourceKind sourceKind = TagSourceKind.Simulator,
        Guid? id = null) =>
        TagDefinition.Create(
            id ?? Guid.NewGuid(),
            projectId ?? ProjectId,
            sourceKind,
            sourceId ?? DefaultSource(sourceKind),
            LevelKey,
            TagDataType.Float,
            TagAccess.Read,
            unit: "%",
            min: TagValue.Float(0),
            max: TagValue.Float(100));

    /// <summary>Outflow: float, m3/s, 0 to 1, read-only.</summary>
    public static TagDefinition Flow(
        Guid? projectId = null,
        Guid? sourceId = null,
        TagSourceKind sourceKind = TagSourceKind.Simulator,
        Guid? id = null) =>
        TagDefinition.Create(
            id ?? Guid.NewGuid(),
            projectId ?? ProjectId,
            sourceKind,
            sourceId ?? DefaultSource(sourceKind),
            FlowKey,
            TagDataType.Float,
            TagAccess.Read,
            unit: "m3/s",
            min: TagValue.Float(0),
            max: TagValue.Float(1));

    /// <summary>Pump state: boolean, read-write, no unit or range.</summary>
    public static TagDefinition PumpEnabled(
        Guid? projectId = null,
        Guid? sourceId = null,
        TagSourceKind sourceKind = TagSourceKind.Simulator,
        Guid? id = null) =>
        TagDefinition.Create(
            id ?? Guid.NewGuid(),
            projectId ?? ProjectId,
            sourceKind,
            sourceId ?? DefaultSource(sourceKind),
            PumpEnabledKey,
            TagDataType.Boolean,
            TagAccess.ReadWrite);

    /// <summary>
    /// Pump state with the key of the SC-02 tank manifest (<c>pump_enabled</c>): boolean, read-write, no unit or range.
    /// </summary>
    public static TagDefinition ManifestPumpEnabled(
        Guid? projectId = null,
        Guid? sourceId = null,
        TagSourceKind sourceKind = TagSourceKind.Simulator,
        Guid? id = null) =>
        TagDefinition.Create(
            id ?? Guid.NewGuid(),
            projectId ?? ProjectId,
            sourceKind,
            sourceId ?? DefaultSource(sourceKind),
            PumpEnabledManifestKey,
            TagDataType.Boolean,
            TagAccess.ReadWrite);

    /// <summary>The three tank tags of one source: level, flow and pump.enabled.</summary>
    public static IReadOnlyList<TagDefinition> Tank(
        Guid? projectId = null,
        Guid? sourceId = null,
        TagSourceKind sourceKind = TagSourceKind.Simulator) =>
        new[]
        {
            Level(projectId, sourceId, sourceKind),
            Flow(projectId, sourceId, sourceKind),
            PumpEnabled(projectId, sourceId, sourceKind)
        };

    /// <summary>A reading of <paramref name="tag"/>; defaults to GOOD, sequence 1, simulation time 0 and <see cref="ReceivedAt"/>.</summary>
    public static TagReading Reading(
        TagDefinition tag,
        TagValue? value,
        TagQuality quality = TagQuality.Good,
        long sequence = 1,
        double simulatedAtSeconds = 0,
        DateTimeOffset? receivedAt = null) =>
        TagReading.Create(
            tag,
            value,
            quality,
            sequence,
            TimeSpan.FromSeconds(simulatedAtSeconds),
            receivedAt ?? ReceivedAt);

    /// <summary>The telemetry example of specification 7.1: level 52.5 %, GOOD, sequence 302, 302 s of simulation.</summary>
    public static TagReading SpecificationLevelReading(TagDefinition level) =>
        Reading(level, TagValue.Float(52.5), TagQuality.Good, sequence: 302, simulatedAtSeconds: 302.0);

    private static Guid DefaultSource(TagSourceKind sourceKind) =>
        sourceKind == TagSourceKind.Csv ? CsvDataset : InstanceA;
}
