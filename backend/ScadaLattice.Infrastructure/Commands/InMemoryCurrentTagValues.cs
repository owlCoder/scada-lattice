using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands.Interlocks;

namespace ScadaLattice.Infrastructure.Commands;

/// <summary>
/// Process-local current tag values for Development and tests, keyed by project, instance and tag key.
/// Values are immutable, so they are shared without copying. Every read and write runs under one lock.
/// </summary>
public sealed class InMemoryCurrentTagValues : ICurrentTagValues
{
    private readonly object _gate = new();
    private readonly Dictionary<CurrentTagKey, CurrentTagValue> _values = new();

    public Task<IReadOnlyDictionary<string, CurrentTagValue>> GetAsync(
        Guid projectId,
        Guid instanceId,
        IReadOnlyCollection<string> tagKeys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tagKeys);
        cancellationToken.ThrowIfCancellationRequested();

        var result = new Dictionary<string, CurrentTagValue>(StringComparer.Ordinal);
        lock (_gate)
        {
            foreach (var key in tagKeys)
            {
                if (key is not null && _values.TryGetValue(new CurrentTagKey(projectId, instanceId, key), out var value))
                {
                    result[key] = value;
                }
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, CurrentTagValue>>(result);
    }

    /// <summary>Stores or replaces the current value of one tag of an instance.</summary>
    public void Set(Guid projectId, Guid instanceId, string tagKey, CurrentTagValue value)
    {
        ArgumentException.ThrowIfNullOrEmpty(tagKey);
        ArgumentNullException.ThrowIfNull(value);

        lock (_gate)
        {
            _values[new CurrentTagKey(projectId, instanceId, tagKey)] = value;
        }
    }

    /// <summary>Forgets the current value of one tag. Returns false when there was none.</summary>
    public bool Remove(Guid projectId, Guid instanceId, string tagKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(tagKey);

        lock (_gate)
        {
            return _values.Remove(new CurrentTagKey(projectId, instanceId, tagKey));
        }
    }

    private readonly record struct CurrentTagKey(Guid ProjectId, Guid InstanceId, string TagKey);
}
