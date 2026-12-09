using System.Text.Json;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.Domain.HMI;

public static class ScreenDefinitionValidator
{
    public const string SupportedSchemaVersion = "1.0";

    public static void Validate(ScreenDefinition? definition)
    {
        if (definition is null)
        {
            throw new InvalidScreenDefinitionException("$", "A screen definition is required.");
        }

        if (!string.Equals(definition.SchemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidScreenDefinitionException(
                "schemaVersion",
                $"Only schema version '{SupportedSchemaVersion}' is supported.");
        }

        if (definition.Elements is null)
        {
            throw new InvalidScreenDefinitionException("elements", "Elements are required.");
        }

        var elementIds = new HashSet<string>(StringComparer.Ordinal);
        for (var elementIndex = 0; elementIndex < definition.Elements.Count; elementIndex++)
        {
            var element = definition.Elements[elementIndex];
            var path = $"elements[{elementIndex}]";
            if (element is null)
            {
                throw new InvalidScreenDefinitionException(path, "An element is required.");
            }

            RequireText(element.ElementId, $"{path}.elementId");
            if (!elementIds.Add(element.ElementId))
            {
                throw new InvalidScreenDefinitionException($"{path}.elementId", "Element IDs must be unique.");
            }

            RequireText(element.Kind, $"{path}.kind");
            RequireFinite(element.X, $"{path}.x");
            RequireFinite(element.Y, $"{path}.y");
            RequirePositiveFinite(element.W, $"{path}.w");
            RequirePositiveFinite(element.H, $"{path}.h");

            if (element.Properties is null)
            {
                throw new InvalidScreenDefinitionException($"{path}.properties", "Properties cannot be null.");
            }

            foreach (var property in element.Properties)
            {
                RequireText(property.Key, $"{path}.properties");
                RequireJsonValue(property.Value, $"{path}.properties.{property.Key}");
            }

            if (element.Bindings is null)
            {
                throw new InvalidScreenDefinitionException($"{path}.bindings", "Bindings cannot be null.");
            }

            var boundProperties = new HashSet<string>(StringComparer.Ordinal);
            for (var bindingIndex = 0; bindingIndex < element.Bindings.Count; bindingIndex++)
            {
                var binding = element.Bindings[bindingIndex];
                var bindingPath = $"{path}.bindings[{bindingIndex}]";
                if (binding is null)
                {
                    throw new InvalidScreenDefinitionException(bindingPath, "A binding is required.");
                }

                RequireText(binding.Property, $"{bindingPath}.property");
                if (!boundProperties.Add(binding.Property))
                {
                    throw new InvalidScreenDefinitionException(
                        $"{bindingPath}.property",
                        "An element property can have only one binding.");
                }

                RequireId(binding.InstanceId, $"{bindingPath}.instanceId");
                RequireId(binding.TagId, $"{bindingPath}.tagId");
                ValidateMapping(binding.Mapping, $"{bindingPath}.mapping");

                if (binding.Format is not null && binding.Format.Decimals < 0)
                {
                    throw new InvalidScreenDefinitionException(
                        $"{bindingPath}.format.decimals",
                        "Decimals cannot be negative.");
                }

                if (binding.Format is not null
                    && (binding.Format.Suffix is null || binding.Format.Suffix.Any(char.IsControl)))
                {
                    throw new InvalidScreenDefinitionException(
                        $"{bindingPath}.format.suffix",
                        "Suffix must not contain control characters or be null.");
                }
            }

            if (element.Command is not null)
            {
                RequireText(element.Command.InstanceId, $"{path}.command.instanceId");
                RequireText(element.Command.CommandId, $"{path}.command.commandId");
                if (element.Command.Args is not null)
                {
                    foreach (var argument in element.Command.Args)
                    {
                        RequireText(argument.Key, $"{path}.command.args");
                        RequireJsonValue(argument.Value, $"{path}.command.args.{argument.Key}");
                    }
                }
            }

            if (element.ExtensionData is not null)
            {
                foreach (var extension in element.ExtensionData)
                {
                    RequireText(extension.Key, $"{path}.extensionData");
                    RequireJsonValue(extension.Value, $"{path}.{extension.Key}");
                }
            }
        }
    }

    private static void ValidateMapping(IReadOnlyDictionary<string, string>? mapping, string path)
    {
        if (mapping is null)
        {
            return;
        }

        foreach (var entry in mapping)
        {
            RequireText(entry.Key, path);
            RequireText(entry.Value, $"{path}.{entry.Key}");
        }
    }

    private static void RequireId(Guid value, string field)
    {
        if (value == Guid.Empty)
        {
            throw new InvalidScreenDefinitionException(field, "A non-empty identifier is required.");
        }
    }

    private static void RequireText(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidScreenDefinitionException(field, "A non-empty value is required.");
        }

        if (value.Any(char.IsControl))
        {
            throw new InvalidScreenDefinitionException(field, "Control characters are not allowed.");
        }
    }

    private static void RequireFinite(double value, string field)
    {
        if (!double.IsFinite(value))
        {
            throw new InvalidScreenDefinitionException(field, "The value must be finite.");
        }
    }

    private static void RequirePositiveFinite(double value, string field)
    {
        RequireFinite(value, field);
        if (value <= 0)
        {
            throw new InvalidScreenDefinitionException(field, "The value must be greater than zero.");
        }
    }

    private static void RequireJsonValue(JsonElement value, string field)
    {
        if (value.ValueKind == JsonValueKind.Undefined)
        {
            throw new InvalidScreenDefinitionException(field, "The JSON value is undefined.");
        }
    }
}
