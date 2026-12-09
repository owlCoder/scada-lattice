using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Adapters.Rest.Simulators;

/// <summary>Turns simulator types into response DTOs with the text tokens of the public contracts.</summary>
internal static class SimulatorResponseMapper
{
    public static SimulatorDefinitionResponse ToResponse(SimulatorManifest manifest) =>
        new(
            manifest.DefinitionId,
            manifest.Name,
            manifest.SchemaVersion,
            manifest.Parameters,
            manifest.Tags.Select(ToResponse).ToArray(),
            manifest.Commands
                .Select(command => new CommandResponse(
                    command.Id,
                    command.Args.ToDictionary(arg => arg.Key, arg => Token(arg.Value))))
                .ToArray());

    public static TagResponse ToResponse(TagDescriptor tag) =>
        new(tag.Id, Token(tag.Type), Token(tag.Access), tag.Unit, tag.Min, tag.Max);

    public static InstanceResponse ToResponse(SimulatorInstance instance) =>
        new(
            instance.Id,
            instance.ProjectId,
            instance.DefinitionId,
            instance.Name,
            Token(instance.State),
            instance.StateVersion,
            instance.Parameters);

    public static string Token(InstanceState state) => state switch
    {
        InstanceState.Created => "CREATED",
        InstanceState.Ready => "READY",
        InstanceState.Running => "RUNNING",
        InstanceState.Paused => "PAUSED",
        InstanceState.Stopped => "STOPPED",
        InstanceState.Error => "ERROR",
        _ => throw new InvalidOperationException("Unknown instance state.")
    };

    private static string Token(SimulatorValueType type) => type switch
    {
        SimulatorValueType.Float => "float",
        SimulatorValueType.Integer => "integer",
        SimulatorValueType.Boolean => "boolean",
        _ => throw new InvalidOperationException("Unknown value type.")
    };

    private static string Token(SimulatorTagAccess access) => access switch
    {
        SimulatorTagAccess.Read => "read",
        SimulatorTagAccess.ReadWrite => "readwrite",
        _ => throw new InvalidOperationException("Unknown tag access.")
    };
}