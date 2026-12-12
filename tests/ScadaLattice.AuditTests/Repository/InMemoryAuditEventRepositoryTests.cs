using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;

namespace ScadaLattice.AuditTests.Repository;

public sealed class InMemoryAuditEventRepositoryTests : AuditEventRepositoryContractTests
{
    protected override Task<IAuditEventRepository> CreateAsync() =>
        Task.FromResult<IAuditEventRepository>(new InMemoryAuditEventRepository());
}
