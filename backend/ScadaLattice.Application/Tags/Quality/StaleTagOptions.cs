namespace ScadaLattice.Application.Tags.Quality;

/// <summary>Settings of <see cref="StaleTagMonitor"/>. The defaults work without any configuration.</summary>
public sealed class StaleTagOptions
{
    /// <summary>A measurement older than this is STALE (<c>freshness_limit</c>, specification 6.2).</summary>
    public TimeSpan FreshnessLimit { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How often the monitor reads every current value. A value shows STALE at most this long after the limit.
    /// </summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromSeconds(5);
}
