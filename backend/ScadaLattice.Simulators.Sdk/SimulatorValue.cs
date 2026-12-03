namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// A typed value of a tag or a command argument: a float, an integer or a boolean.
/// An integer is kept as <see cref="long"/> and never passes through <see cref="double"/>.
/// </summary>
public readonly record struct SimulatorValue
{
    private readonly double _float;
    private readonly long _integer;
    private readonly bool _boolean;

    private SimulatorValue(SimulatorValueType type, double floatValue, long integerValue, bool booleanValue)
    {
        Type = type;
        _float = floatValue;
        _integer = integerValue;
        _boolean = booleanValue;
    }

    public SimulatorValueType Type { get; }

    public static SimulatorValue Float(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A float value must be finite.");
        }

        return new SimulatorValue(SimulatorValueType.Float, value, 0, false);
    }

    public static SimulatorValue Integer(long value) =>
        new(SimulatorValueType.Integer, 0, value, false);

    public static SimulatorValue Boolean(bool value) =>
        new(SimulatorValueType.Boolean, 0, 0, value);

    public double AsFloat() =>
        Type == SimulatorValueType.Float ? _float : throw WrongType(SimulatorValueType.Float);

    public long AsInteger() =>
        Type == SimulatorValueType.Integer ? _integer : throw WrongType(SimulatorValueType.Integer);

    public bool AsBoolean() =>
        Type == SimulatorValueType.Boolean ? _boolean : throw WrongType(SimulatorValueType.Boolean);

    private InvalidOperationException WrongType(SimulatorValueType requested) =>
        new($"The value is {Type}, not {requested}.");
}