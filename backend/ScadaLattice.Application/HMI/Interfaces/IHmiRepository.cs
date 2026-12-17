using ScadaLattice.Domain.HMI;

namespace ScadaLattice.Application.HMI.Interfaces
{
    public interface IHmiRepository
    {
        Task<HmiScreen?> GetScreenAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default);
        Task<HmiScreen?> GetByProjectAndNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<HmiScreen>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken = default);
        Task<HmiScreenVersion?> GetPublishedVersionAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default);
        Task AddScreenAsync(HmiScreen screen, CancellationToken cancellationToken = default);
        Task UpdateScreenAsync(HmiScreen screen, int expectedEditVersion, CancellationToken cancellationToken = default);
    }
}
