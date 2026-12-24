using System.Collections.Concurrent;
using ScadaLattice.Application.Authentication;

namespace ScadaLattice.Infrastructure.Authentication;

/// <summary>Development and test store. Data is lost when the process ends.</summary>
public sealed class InMemoryCredentialStore : ICredentialStore
{
    private readonly ConcurrentDictionary<string, string> _hashes = new(StringComparer.Ordinal);

    public Task<string?> GetPasswordHashAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_hashes.TryGetValue(userId, out var hash) ? hash : null);

    public Task<bool> SetPasswordHashAsync(
        string userId, string passwordHash, CancellationToken cancellationToken = default)
    {
        _hashes[userId] = passwordHash;
        return Task.FromResult(true);
    }
}
