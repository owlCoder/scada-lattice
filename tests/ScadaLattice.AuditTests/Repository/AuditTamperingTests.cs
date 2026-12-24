using System.Reflection;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;
using ScadaLattice.Infrastructure.AuditRepository.Postgres;

namespace ScadaLattice.AuditTests.Repository;

/// <summary>
/// SC-09: nobody may change the audit. These tests fail as soon as anyone adds a way to update or delete an event.
/// </summary>
public sealed class AuditTamperingTests
{
    private static readonly string[] AllowedOperations = { "AppendAsync", "QueryAsync" };

    [Fact]
    public void The_repository_port_can_only_append_and_query()
    {
        var operations = typeof(IAuditEventRepository).GetMethods().Select(method => method.Name).Order();

        Assert.Equal(AllowedOperations, operations);
    }

    [Theory]
    [InlineData(typeof(InMemoryAuditEventRepository))]
    [InlineData(typeof(PostgresAuditEventRepository))]
    public void Repository_implementations_expose_no_other_public_operations(Type repository)
    {
        var operations = repository
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName)
            .Select(method => method.Name)
            .Order();

        Assert.Equal(AllowedOperations, operations);
    }

    [Fact]
    public void An_audit_event_cannot_be_changed_after_it_is_created()
    {
        var properties = typeof(AuditEvent).GetProperties(BindingFlags.Public | BindingFlags.Instance);

        Assert.NotEmpty(properties);
        Assert.All(properties, property => Assert.Null(property.SetMethod));
        Assert.Empty(typeof(AuditEvent).GetConstructors(BindingFlags.Public | BindingFlags.Instance));
        Assert.Empty(typeof(AuditEvent).GetFields(BindingFlags.Public | BindingFlags.Instance));
    }
}
