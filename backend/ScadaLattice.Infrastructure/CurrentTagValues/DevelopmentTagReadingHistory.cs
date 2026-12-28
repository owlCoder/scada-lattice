using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

/// <summary>
/// Stand-in for the signal history until the SC-07 adapter for <see cref="ITagReadingHistory"/> is registered.
/// It keeps nothing, and says so once in the log. Development only.
/// </summary>
public sealed class DevelopmentTagReadingHistory : ITagReadingHistory
{
    public DevelopmentTagReadingHistory(ILogger<DevelopmentTagReadingHistory> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        logger.LogWarning("Signal history (SC-07) is not connected. Tag readings are not kept in history.");
    }

    public Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
