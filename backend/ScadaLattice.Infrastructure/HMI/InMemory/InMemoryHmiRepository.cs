using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;

namespace ScadaLattice.Infrastructure.HMI.InMemory
{
    public sealed class InMemoryHmiRepository : IHmiRepository
    {
        private readonly object _gate = new();
        private Dictionary<Guid, HmiScreenEntity> _screens = new();

        public Task<HmiScreen?> GetScreenAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                var found = _screens.TryGetValue(screenId, out var entity) && entity.ProjectId == projectId;
                return Task.FromResult<HmiScreen?>(found ? HmiMapper.ToDomain(entity!) : null);
            }
        }

        public Task<HmiScreen?> GetByProjectAndNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                var entity = _screens.Values.SingleOrDefault(s => s.ProjectId == projectId && s.Name == name);
                return Task.FromResult<HmiScreen?>(entity is null ? null : HmiMapper.ToDomain(entity));
            }
        }

        public Task<IReadOnlyList<HmiScreen>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                IReadOnlyList<HmiScreen> result = _screens.Values
                    .Where(s => s.ProjectId == projectId)
                    .OrderBy(s => s.Name)
                    .Select(HmiMapper.ToDomain)
                    .ToList();
                return Task.FromResult(result);
            }
        }

        public Task<HmiScreenVersion?> GetPublishedVersionAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                var found = _screens.TryGetValue(screenId, out var entity) && entity.ProjectId == projectId;
                return Task.FromResult(found ? HmiMapper.ToDomain(entity!).Published : null);
            }
        }

        public Task AddScreenAsync(HmiScreen screen, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(screen);
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                if (_screens.Values.Any(s => s.ProjectId == screen.ProjectId && s.Name == screen.Name))
                    throw new HmiDuplicateScreenNameException(screen.ProjectId, screen.Name);

                if (_screens.ContainsKey(screen.Id))
                    throw new InvalidOperationException($"Ekran '{screen.Id}' već postoji.");

                _screens[screen.Id] = HmiMapper.ToEntity(screen);
            }

            return Task.CompletedTask;
        }

        public Task UpdateScreenAsync(HmiScreen screen, int expectedEditVersion, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(screen);
            cancellationToken.ThrowIfCancellationRequested();

            lock (_gate)
            {
                if (!_screens.TryGetValue(screen.Id, out var stored))
                    throw new KeyNotFoundException($"HMI screen '{screen.Id}' was not found.");

                // Isto što radi WHERE edit_version = @expected u Postgres-u.
                if (stored.EditVersion != expectedEditVersion)
                    throw new HmiConcurrencyException(screen.Id, expectedEditVersion, stored.EditVersion);

                _screens[screen.Id] = HmiMapper.ToEntity(screen);
            }

            return Task.CompletedTask;
        }
        internal object Capture()
        {
            lock (_gate)
            {
                return _screens.ToDictionary(
                    pair => pair.Key,
                    pair => HmiMapper.ToEntity(HmiMapper.ToDomain(pair.Value)));
            }
        }

        internal void Restore(object snapshot)
        {
            lock (_gate)
            {
                _screens = (Dictionary<Guid, HmiScreenEntity>)snapshot;
            }
        }
    }
}
