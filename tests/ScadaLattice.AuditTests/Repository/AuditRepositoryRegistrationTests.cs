using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;

namespace ScadaLattice.AuditTests.Repository;

public sealed class AuditRepositoryRegistrationTests
{
    [Fact]
    public void The_in_memory_repository_is_registered_as_one_shared_instance()
    {
        var services = new ServiceCollection();

        services.AddInMemoryAuditRepository();

        using var provider = services.BuildServiceProvider();
        var first = provider.GetRequiredService<IAuditEventRepository>();
        var second = provider.GetRequiredService<IAuditEventRepository>();
        Assert.IsType<InMemoryAuditEventRepository>(first);
        Assert.Same(first, second);
    }
}
