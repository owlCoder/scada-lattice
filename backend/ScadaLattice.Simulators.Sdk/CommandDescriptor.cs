namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// One command a simulator model accepts, with the type of each argument and, optionally, the allowed
/// range of its numeric arguments. An argument without a range accepts any value of its type.
/// </summary>
public sealed record CommandDescriptor(
    string Id,
    IReadOnlyDictionary<string, SimulatorValueType> Args,
    IReadOnlyDictionary<string, CommandArgRange>? Ranges = null)
{
    public IReadOnlyDictionary<string, CommandArgRange>? Ranges { get; } = CheckRanges(Id, Args, Ranges);

    /// <summary>The range declared for the argument, or null when the argument is unbounded.</summary>
    public CommandArgRange? RangeOf(string argName) =>
        Ranges is not null && Ranges.TryGetValue(argName, out var range) ? range : null;

    private static IReadOnlyDictionary<string, CommandArgRange>? CheckRanges(
        string id,
        IReadOnlyDictionary<string, SimulatorValueType> args,
        IReadOnlyDictionary<string, CommandArgRange>? ranges)
    {
        if (ranges is null)
        {
            return null;
        }

        ArgumentNullException.ThrowIfNull(args);

        foreach (var (argName, range) in ranges)
        {
            if (range is null)
            {
                throw new ArgumentException($"Command '{id}' declares a null range for argument '{argName}'.", nameof(ranges));
            }

            if (!args.TryGetValue(argName, out var type))
            {
                throw new ArgumentException($"Command '{id}' declares a range for unknown argument '{argName}'.", nameof(ranges));
            }

            if (type == SimulatorValueType.Boolean)
            {
                throw new ArgumentException($"Command '{id}' declares a range for boolean argument '{argName}'.", nameof(ranges));
            }
        }

        return ranges;
    }
}
