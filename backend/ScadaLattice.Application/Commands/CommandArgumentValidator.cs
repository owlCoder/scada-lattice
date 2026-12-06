using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Checks a command request against the simulator manifest before anything reaches the model: the command must be
/// declared, every declared argument present and no other, each value of the declared type and within its range.
/// </summary>
/// <remarks>
/// The REST adapter turns JSON arguments into plain values: <c>true</c>/<c>false</c> into <see cref="bool"/>,
/// a whole number into <see cref="long"/>, any other number into <see cref="double"/>, and passes everything else
/// as it is, so it is rejected here. A boolean argument takes only a <see cref="bool"/>, an integer argument only a
/// <see cref="long"/> or <see cref="int"/>, and a float argument any finite number. Checks run in a fixed order
/// (missing, undeclared, then each declared argument in ordinal name order), so the same request always gets the
/// same error. Messages never repeat a submitted value or an undeclared argument name.
/// </remarks>
public static class CommandArgumentValidator
{
    /// <summary>Field reported when the request sends an argument the command does not declare.</summary>
    public const string UndeclaredArgumentField = "args";

    public static ValidatedCommand Validate(
        SimulatorManifest manifest,
        string? commandId,
        IReadOnlyDictionary<string, object?>? args)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        var descriptor = manifest.Commands.FirstOrDefault(command => string.Equals(command.Id, commandId, StringComparison.Ordinal))
            ?? throw new UnknownCommandException();

        var given = args ?? new Dictionary<string, object?>();
        var declaredNames = descriptor.Args.Keys.OrderBy(name => name, StringComparer.Ordinal).ToList();

        foreach (var name in declaredNames)
        {
            if (!given.ContainsKey(name))
            {
                throw new InvalidCommandArgumentsException(name, "The argument is required.");
            }
        }

        if (given.Keys.Any(name => !descriptor.Args.ContainsKey(name)))
        {
            throw new InvalidCommandArgumentsException(
                UndeclaredArgumentField, "An argument is not declared by the command.");
        }

        var values = new Dictionary<string, SimulatorValue>(StringComparer.Ordinal);
        var tagValues = new Dictionary<string, TagValue>(StringComparer.Ordinal);
        foreach (var name in declaredNames)
        {
            var value = ToSimulatorValue(name, descriptor.Args[name], given[name]);

            var range = descriptor.RangeOf(name);
            if (range is not null && !range.Contains(value))
            {
                throw new CommandArgumentOutOfRangeException(name, range.Min, range.Max);
            }

            values[name] = value;
            tagValues[name] = ToTagValue(value);
        }

        return new ValidatedCommand(descriptor, values, tagValues);
    }

    private static SimulatorValue ToSimulatorValue(string name, SimulatorValueType type, object? raw)
    {
        if (raw is null)
        {
            throw new InvalidCommandArgumentsException(name, "The argument needs a value.");
        }

        switch (type)
        {
            case SimulatorValueType.Boolean when raw is bool boolean:
                return SimulatorValue.Boolean(boolean);

            case SimulatorValueType.Integer when raw is long integer:
                return SimulatorValue.Integer(integer);

            case SimulatorValueType.Integer when raw is int integer:
                return SimulatorValue.Integer(integer);

            case SimulatorValueType.Float:
                var number = raw switch
                {
                    double d => d,
                    float f => f,
                    long l => l,
                    int i => i,
                    _ => (double?)null
                };

                if (number is null)
                {
                    break;
                }

                if (!double.IsFinite(number.Value))
                {
                    throw new InvalidCommandArgumentsException(name, "The argument must be a finite number.");
                }

                return SimulatorValue.Float(number.Value);
        }

        throw new InvalidCommandArgumentsException(name, $"The argument must be a {Describe(type)}.");
    }

    private static TagValue ToTagValue(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Float => TagValue.Float(value.AsFloat()),
        SimulatorValueType.Integer => TagValue.Integer(value.AsInteger()),
        _ => TagValue.Boolean(value.AsBoolean())
    };

    private static string Describe(SimulatorValueType type) => type switch
    {
        SimulatorValueType.Float => "number",
        SimulatorValueType.Integer => "whole number",
        _ => "boolean"
    };
}
