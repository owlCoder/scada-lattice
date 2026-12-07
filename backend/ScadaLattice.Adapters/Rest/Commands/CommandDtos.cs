using System.Text.Json;
using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Adapters.Rest.Commands;

public sealed record ExecuteCommandRequest(
    string? CommandId,
    JsonElement Args,
    int ExpectedStateVersion,
    string? IdempotencyKey)
{
    internal IReadOnlyDictionary<string, object?> ReadArguments()
    {
        if (Args.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidCommandArgumentsException("args", "Command arguments must be a JSON object.");
        }

        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in Args.EnumerateObject())
        {
            if (!result.TryAdd(property.Name, ReadValue(property.Value)))
            {
                throw new InvalidCommandArgumentsException("args", "An argument cannot be specified more than once.");
            }
        }

        return result;
    }

    private static object? ReadValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number when element.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number when element.TryGetDouble(out var real) => real,
        JsonValueKind.Null => null,
        _ => element
    };
}

public sealed record ExecuteCommandResponse(Guid CommandExecutionId, string Outcome, int StateVersion, string CorrelationId);

public sealed record CommandHistoryResponse(IReadOnlyList<CommandExecutionResponse> Items, int Page, int PageSize, int TotalCount);

public sealed record CommandExecutionResponse(
    Guid CommandExecutionId,
    string CommandId,
    IReadOnlyDictionary<string, object> Args,
    string ActorId,
    string Outcome,
    string? ReasonCode,
    string? Reason,
    int ExpectedStateVersion,
    int? ResultingStateVersion,
    string CorrelationId,
    DateTimeOffset ReceivedAt,
    DateTimeOffset? CompletedAt)
{
    internal static CommandExecutionResponse From(CommandExecutionSummary execution) =>
        new(execution.CommandExecutionId, execution.CommandId,
            execution.Args.ToDictionary(pair => pair.Key, pair => ReadValue(pair.Value), StringComparer.Ordinal),
            execution.ActorId, execution.Outcome.ToString().ToUpperInvariant(), execution.ReasonCode,
            execution.ReasonCode == CommandReasonCodes.SimulatorRejected ? CommandApiErrors.ModelRefusal : execution.Reason,
            execution.ExpectedStateVersion, execution.ResultingStateVersion,
            execution.CorrelationId, execution.ReceivedAt, execution.CompletedAt);

    private static object ReadValue(TagValue value) => value.DataType switch
    {
        TagDataType.Boolean => value.AsBoolean(),
        TagDataType.Integer => value.AsInteger(),
        TagDataType.Float => value.AsFloat(),
        _ => throw new InvalidOperationException("The command has an unsupported argument type.")
    };
}

public sealed record CommandTargetResponse(
    Guid InstanceId,
    string Name,
    string State,
    int StateVersion,
    bool? PumpEnabled,
    double? LevelPercent,
    IReadOnlyList<CommandDescriptorResponse> Commands)
{
    internal static CommandTargetResponse From(CommandTargetSnapshot target)
    {
        var pump = target.Samples.FirstOrDefault(sample => sample.TagId == "pump_enabled");
        var level = target.Samples.FirstOrDefault(sample => sample.TagId == "level");
        return new CommandTargetResponse(
            target.InstanceId, target.Name, target.State.ToString().ToUpperInvariant(), target.StateVersion,
            pump?.Value.Type == SimulatorValueType.Boolean ? pump.Value.AsBoolean() : null,
            level?.Value.Type == SimulatorValueType.Float ? level.Value.AsFloat() : null,
            target.Commands.Select(CommandDescriptorResponse.From).ToArray());
    }
}

public sealed record CommandDescriptorResponse(string CommandId, IReadOnlyList<CommandArgumentResponse> Arguments)
{
    internal static CommandDescriptorResponse From(CommandDescriptor command) =>
        new(command.Id, command.Args.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
        {
            var range = command.RangeOf(pair.Key);
            return new CommandArgumentResponse(
                pair.Key, pair.Value.ToString().ToLowerInvariant(), range?.Min, range?.Max);
        }).ToArray());
}

public sealed record CommandArgumentResponse(string Name, string Type, double? Minimum, double? Maximum);
