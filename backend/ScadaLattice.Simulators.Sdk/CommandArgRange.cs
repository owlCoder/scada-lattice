namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// Allowed values of one numeric command argument. Both bounds are inclusive; a missing bound leaves
/// that side open. An integer value is compared exactly and never converted to <see cref="double"/>.
/// </summary>
public sealed record CommandArgRange
{
    // 2^63 as a double: the first value above long.MaxValue.
    private const double TwoToThe63 = 9223372036854775808.0;

    public CommandArgRange(double? min = null, double? max = null)
    {
        if (min is { } lower && !double.IsFinite(lower))
        {
            throw new ArgumentOutOfRangeException(nameof(min), "A range bound must be finite.");
        }

        if (max is { } upper && !double.IsFinite(upper))
        {
            throw new ArgumentOutOfRangeException(nameof(max), "A range bound must be finite.");
        }

        if (min > max)
        {
            throw new ArgumentException($"The minimum {min} is greater than the maximum {max}.", nameof(min));
        }

        Min = min;
        Max = max;
    }

    public double? Min { get; }

    public double? Max { get; }

    /// <summary>Whether a float or integer value lies within the range. A boolean has no range.</summary>
    public bool Contains(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Float => Contains(value.AsFloat()),
        SimulatorValueType.Integer => Contains(value.AsInteger()),
        _ => throw new InvalidOperationException($"A {value.Type} value has no range.")
    };

    private bool Contains(double value) =>
        (Min is not { } min || value >= min) && (Max is not { } max || value <= max);

    private bool Contains(long value) =>
        (Min is not { } min || Compare(value, min) >= 0) && (Max is not { } max || Compare(value, max) <= 0);

    /// <summary>Compares an integer with a finite double without losing precision.</summary>
    private static int Compare(long value, double bound)
    {
        if (bound >= TwoToThe63)
        {
            return -1;
        }

        if (bound < -TwoToThe63)
        {
            return 1;
        }

        // Within [-2^63, 2^63) the floor of the bound is exactly representable as a long.
        var floor = Math.Floor(bound);
        var wholePart = (long)floor;
        if (value != wholePart)
        {
            return value < wholePart ? -1 : 1;
        }

        return bound == floor ? 0 : -1;
    }
}
