using System.Collections.Concurrent;

namespace ScadaLattice.Application.Tags.Storage;

/// <summary>
/// Finds lost messages: the sequence of a source grows by one with every step, so a jump means that the steps in between
/// never arrived. Kept in memory for the life of the application, one number per source.
/// </summary>
public sealed class StepSequenceTracker
{
    private readonly ConcurrentDictionary<Guid, long> _highest = new();

    /// <summary>
    /// Remembers the sequence and returns how many steps are missing before it. The first step of a source and
    /// a late or repeated step give zero.
    /// </summary>
    public long CountMissing(Guid sourceId, long sequence)
    {
        long missing = 0;
        _highest.AddOrUpdate(
            sourceId,
            _ =>
            {
                missing = 0;
                return sequence;
            },
            (_, highest) =>
            {
                missing = sequence > highest ? sequence - highest - 1 : 0;
                return Math.Max(highest, sequence);
            });
        return missing;
    }
}
