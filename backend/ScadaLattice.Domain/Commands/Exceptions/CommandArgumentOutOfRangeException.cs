namespace ScadaLattice.Domain.Commands;

/// <summary>
/// A numeric argument lies outside the range the simulator declares for it. <see cref="Min"/> and <see cref="Max"/>
/// are the declared bounds (null for an open side), never the submitted value. Nothing was executed.
/// </summary>
public sealed class CommandArgumentOutOfRangeException : CommandException
{
    public const string ErrorCode = "COMMAND_ARG_OUT_OF_RANGE";

    public CommandArgumentOutOfRangeException(string argument, double? min, double? max)
        : base(ErrorCode, $"Argument '{argument}' is outside the allowed range.")
    {
        Argument = argument;
        Min = min;
        Max = max;
    }

    public string Argument { get; }

    public double? Min { get; }

    public double? Max { get; }
}
