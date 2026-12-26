using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Simulators.Conveyor;

/// <summary>
/// A conveyor belt that carries items from its start to its end. It is the second simulator of the platform
/// and is added only through the SDK and a manifest, without any change to the SCADA core (AT-SC-08).
/// </summary>
public sealed class ConveyorModelFactory : ISimulatorModelFactory
{
    public const string LengthM = "lengthM";
    public const string SpeedMPerS = "speedMPerS";
    public const string ItemSpacingM = "itemSpacingM";

    public const string SpeedTag = "speed";
    public const string RunningTag = "running";
    public const string ItemsDeliveredTag = "items_delivered";

    public const string SetRunningCommand = "set_running";
    public const string RunningArg = "running";
    public const string SetSpeedCommand = "set_speed";
    public const string SpeedArg = "speed";

    /// <summary>The highest belt speed the model accepts, as a parameter or through a command.</summary>
    public const double MaxSpeedMPerS = 5;

    public SimulatorManifest Manifest { get; } = new(
        SchemaVersion: "1.0",
        DefinitionId: "conveyor-model",
        Name: "Transportna traka",
        Parameters: new Dictionary<string, double>
        {
            [LengthM] = 10,
            [SpeedMPerS] = 0.5,
            [ItemSpacingM] = 2
        },
        Tags: new[]
        {
            new TagDescriptor(SpeedTag, SimulatorValueType.Float, SimulatorTagAccess.ReadWrite, "m/s", 0, MaxSpeedMPerS),
            new TagDescriptor(RunningTag, SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite),
            new TagDescriptor(ItemsDeliveredTag, SimulatorValueType.Integer, SimulatorTagAccess.Read, Min: 0)
        },
        Commands: new[]
        {
            new CommandDescriptor(
                SetRunningCommand,
                new Dictionary<string, SimulatorValueType> { [RunningArg] = SimulatorValueType.Boolean }),
            new CommandDescriptor(
                SetSpeedCommand,
                new Dictionary<string, SimulatorValueType> { [SpeedArg] = SimulatorValueType.Float })
        });

    public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters) =>
        new ConveyorModel(
            parameters[LengthM],
            parameters[SpeedMPerS],
            parameters[ItemSpacingM]);
}
