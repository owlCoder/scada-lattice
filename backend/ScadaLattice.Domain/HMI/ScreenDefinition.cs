using System.Text.Json.Serialization;

namespace ScadaLattice.Domain.HMI;

public sealed class ScreenDefinition
{
    [JsonPropertyName("schemaVersion")]
    public string SchemaVersion { get; init; } = string.Empty;

    [JsonPropertyName("elements")]
    public List<ScreenElement> Elements { get; init; } = new();
}
