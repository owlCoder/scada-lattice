using System.Globalization;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.HMI;

public sealed class HmiScreenBindingValidator
{
    private readonly ITagLookup _tags;

    public HmiScreenBindingValidator(ITagLookup tags)
    {
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
    }

    public async Task ValidateForPublishAsync(Guid projectId, ScreenDefinition definition, CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new InvalidScreenDefinitionException("projectId", "A non-empty project identifier is required.");
        }

        ScreenDefinitionValidator.Validate(definition);

        for (var elementIndex = 0; elementIndex < definition.Elements.Count; elementIndex++)
        {
            var element = definition.Elements[elementIndex];
            for (var bindingIndex = 0; bindingIndex < element.Bindings.Count; bindingIndex++)
            {
                var binding = element.Bindings[bindingIndex];
                var path = $"elements[{elementIndex}].bindings[{bindingIndex}]";
                var tag = await _tags.GetAsync(projectId, binding.TagId, cancellationToken)
                    .ConfigureAwait(false);

                if (tag is null)
                {
                    throw new InvalidScreenDefinitionException($"{path}.tagId", "The tag does not exist in this project.");
                }

                if (tag.ProjectId != projectId)
                {
                    throw new InvalidScreenDefinitionException($"{path}.tagId", "The tag does not belong to this project.");
                }

                if (tag.SourceId != binding.InstanceId)
                {
                    throw new InvalidScreenDefinitionException($"{path}.instanceId", "The selected tag does not belong to this instance.");
                }

                ValidateFormat(binding.Format, tag.DataType, $"{path}.format");
                ValidateMapping(binding.Mapping, tag.DataType, $"{path}.mapping");
            }
        }
    }

    private static void ValidateFormat(BindingFormat? format, TagDataType dataType, string path)
    {
        if (format is not null && dataType is not (TagDataType.Float or TagDataType.Integer))
        {
            throw new InvalidScreenDefinitionException(path, "Numeric formatting can only be used with a numeric tag.");
        }
    }

    private static void ValidateMapping(IReadOnlyDictionary<string, string>? mapping, TagDataType dataType, string path)
    {
        if (mapping is null)
        {
            return;
        }

        foreach (var key in mapping.Keys)
        {
            if (!IsValidMappingKey(key, dataType))
            {
                throw new InvalidScreenDefinitionException($"{path}.{key}", $"The mapping key is not a valid {dataType} value.");
            }
        }
    }

    private static bool IsValidMappingKey(string key, TagDataType dataType) => dataType switch
    {
        TagDataType.Boolean => bool.TryParse(key, out _),
        TagDataType.Integer => long.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        TagDataType.Float =>
            double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && double.IsFinite(value),
        _ => false
    };
}
