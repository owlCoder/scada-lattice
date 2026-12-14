namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// How much faster than real time a replay runs. The specification allows only the three declared factors,
/// so a replay cannot be sped up by an arbitrary amount and lose comparability between two runs.
/// </summary>
public sealed record ReplaySpeed
{
    /// <summary>Real time: one second of the dataset per second.</summary>
    public static readonly ReplaySpeed Real = new(1);

    public static readonly ReplaySpeed TenTimes = new(10);

    public static readonly ReplaySpeed SixtyTimes = new(60);

    private ReplaySpeed(int factor)
    {
        Factor = factor;
    }

    public int Factor { get; }

    /// <summary>The speed with this factor.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The factor is not 1, 10 or 60.</exception>
    public static ReplaySpeed Of(int factor)
    {
        return factor switch
        {
            1 => Real,
            10 => TenTimes,
            60 => SixtyTimes,
            _ => throw new ArgumentOutOfRangeException(nameof(factor), factor, "A replay runs at 1, 10 or 60 times real time.")
        };
    }
}
