using System.Text.Json.Serialization;

namespace ScadaLattice.Domain.HMI;

public sealed class Binding
{
    [JsonPropertyName("property")]
    public string Property { get; init; } = string.Empty;

    [JsonPropertyName("instanceId")]
    public Guid InstanceId { get; init; }

    [JsonPropertyName("tagId")]
    public Guid TagId { get; init; }

    [JsonPropertyName("mapping")]
    public Dictionary<string, string>? Mapping { get; init; }

    [JsonPropertyName("format")]
    public BindingFormat? Format { get; init; }
}
