using System.Text.Json;
using System.Text.Json.Serialization;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.Domain.HMI;

public sealed class ScreenDefinitionSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string Serialize(ScreenDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        EnsureSupportedSchemaVersion(definition.SchemaVersion);

        try
        {
            return JsonSerializer.Serialize(definition, JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidScreenDefinitionJsonException(
                "The screen definition could not be serialized.",
                exception);
        }
    }

    public ScreenDefinition Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidScreenDefinitionJsonException("A JSON screen definition is required.");
        }

        ScreenDefinition definition;
        try
        {
            definition = JsonSerializer.Deserialize<ScreenDefinition>(json, JsonOptions)
                ?? throw new InvalidScreenDefinitionJsonException(
                    "The JSON screen definition cannot be null.");
        }
        catch (JsonException exception)
        {
            throw new InvalidScreenDefinitionJsonException(
                "The JSON screen definition is invalid.",
                exception);
        }

        EnsureSupportedSchemaVersion(definition.SchemaVersion);
        return definition;
    }

    private static void EnsureSupportedSchemaVersion(string? schemaVersion)
    {
        if (!string.Equals(
                schemaVersion,
                ScreenDefinitionValidator.SupportedSchemaVersion,
                StringComparison.Ordinal))
        {
            throw new UnsupportedSchemaVersionException(schemaVersion);
        }
    }
}
