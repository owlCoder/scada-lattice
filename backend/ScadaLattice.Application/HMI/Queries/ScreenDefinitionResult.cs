using System.Text.Json;
using ScadaLattice.Domain.HMI;

namespace ScadaLattice.Application.HMI.Queries;

public sealed record ScreenDefinitionResult(
    string SchemaVersion,
    IReadOnlyList<ScreenElementResult> Elements);

public sealed record ScreenElementResult(
    string ElementId,
    string Kind,
    double X,
    double Y,
    double W,
    double H,
    IReadOnlyDictionary<string, JsonElement> Properties,
    IReadOnlyList<ScreenBindingResult> Bindings,
    ScreenCommandResult? Command,
    IReadOnlyDictionary<string, JsonElement>? ExtensionData);

public sealed record ScreenBindingResult(
    string Property,
    Guid InstanceId,
    Guid TagId,
    IReadOnlyDictionary<string, string>? Mapping,
    ScreenBindingFormatResult? Format);

public sealed record ScreenBindingFormatResult(int Decimals, string Suffix);

public sealed record ScreenCommandResult(
    string InstanceId,
    string CommandId,
    IReadOnlyDictionary<string, JsonElement>? Args);

internal static class ScreenDefinitionResultMapper
{
    public static ScreenDefinitionResult Map(ScreenDefinition definition) =>
        new(
            definition.SchemaVersion,
            Array.AsReadOnly(definition.Elements.Select(Map).ToArray()));

    private static ScreenElementResult Map(ScreenElement element) =>
        new(
            element.ElementId,
            element.Kind,
            element.X,
            element.Y,
            element.W,
            element.H,
            Clone(element.Properties),
            Array.AsReadOnly(element.Bindings.Select(Map).ToArray()),
            element.Command is null ? null : Map(element.Command),
            element.ExtensionData is null ? null : Clone(element.ExtensionData));

    private static ScreenBindingResult Map(Binding binding) =>
        new(
            binding.Property,
            binding.InstanceId,
            binding.TagId,
            binding.Mapping is null
                ? null
                : new Dictionary<string, string>(binding.Mapping, StringComparer.Ordinal),
            binding.Format is null
                ? null
                : new ScreenBindingFormatResult(binding.Format.Decimals, binding.Format.Suffix));

    private static ScreenCommandResult Map(CommandRef command) =>
        new(
            command.InstanceId,
            command.CommandId,
            command.Args is null ? null : Clone(command.Args));

    private static IReadOnlyDictionary<string, JsonElement> Clone(
        IReadOnlyDictionary<string, JsonElement> values) =>
        new Dictionary<string, JsonElement>(
            values.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal),
            StringComparer.Ordinal);
}
