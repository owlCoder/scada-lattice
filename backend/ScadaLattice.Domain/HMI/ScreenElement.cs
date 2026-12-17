using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScadaLattice.Domain.HMI;

public sealed class ScreenElement
{
    [JsonPropertyName("elementId")]
    public string ElementId { get; init; } = string.Empty;

    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    [JsonPropertyName("x")]
    public double X { get; init; }

    [JsonPropertyName("y")]
    public double Y { get; init; }

    [JsonPropertyName("w")]
    public double W { get; init; }

    [JsonPropertyName("h")]
    public double H { get; init; }

    [JsonPropertyName("properties")]
    public Dictionary<string, JsonElement> Properties { get; init; } = new();

    [JsonPropertyName("bindings")]
    public List<Binding> Bindings { get; init; } = new();

    [JsonPropertyName("command")]
    public CommandRef? Command { get; init; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; init; }
}
