namespace ScadaLattice.Infrastructure.ProjectRepository.InMemory;

/// <summary>
/// In-memory state kept outside <see cref="InMemoryProjectStore"/> that must roll back with a unit of work,
/// such as configuration section data in tests and local development.
/// </summary>
public interface IInMemoryTransactionParticipant
{
    object Capture();

    void Restore(object snapshot);
}
