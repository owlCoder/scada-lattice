using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Simulators.Tank;

/// <summary>The tank with a pump from the specification. Creates independent tank models.</summary>
public sealed class TankModelFactory : ISimulatorModelFactory
{
    public const string CapacityM3 = "capacityM3";
    public const string InitialM3 = "initialM3";
    public const string InflowM3PerS = "inflowM3PerS";
    public const string OutflowM3PerS = "outflowM3PerS";

    public const string LevelTag = "level";
    public const string PumpEnabledTag = "pump_enabled";
    public const string SetPumpCommand = "set_pump";
    public const string EnabledArg = "enabled";

    public SimulatorManifest Manifest { get; } = new(
        SchemaVersion: "1.0",
        DefinitionId: "tank-model",
        Name: "Rezervoar sa pumpom",
        Parameters: new Dictionary<string, double>
        {
            [CapacityM3] = 10,
            [InitialM3] = 4,
            [InflowM3PerS] = 0.1,
            [OutflowM3PerS] = 0.05
        },
        Tags: new[]
        {
            new TagDescriptor(LevelTag, SimulatorValueType.Float, SimulatorTagAccess.Read, "%", 0, 100),
            new TagDescriptor(PumpEnabledTag, SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite)
        },
        Commands: new[]
        {
            new CommandDescriptor(
                SetPumpCommand,
                new Dictionary<string, SimulatorValueType> { [EnabledArg] = SimulatorValueType.Boolean })
        });

    public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters) =>
        new TankModel(
            parameters[CapacityM3],
            parameters[InitialM3],
            parameters[InflowM3PerS],
            parameters[OutflowM3PerS]);
}