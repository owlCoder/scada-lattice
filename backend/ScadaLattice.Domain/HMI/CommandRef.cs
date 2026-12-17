using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScadaLattice.Domain.HMI;

public sealed class CommandRef
{
    [JsonPropertyName("instanceId")]
    public string InstanceId { get; init; } = string.Empty;

    [JsonPropertyName("commandId")]
    public string CommandId { get; init; } = string.Empty;

    [JsonPropertyName("args")]
    public Dictionary<string, JsonElement>? Args { get; init; }
}
