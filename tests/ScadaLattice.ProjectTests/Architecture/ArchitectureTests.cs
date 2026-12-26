using System.Reflection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.ProjectTests.Architecture;

/// <summary>
/// Clean Architecture rule: the inner layers do not reference database, web or HTTP frameworks.
/// </summary>
public sealed class ArchitectureTests
{
    private static readonly string[] ForbiddenPrefixes =
    [
        "Microsoft.EntityFrameworkCore",
        "Microsoft.AspNetCore",
        "System.Net.Http",
        "Npgsql"
    ];

    [Fact]
    public void Domain_does_not_depend_on_infrastructure() =>
        AssertNoForbiddenReferences(typeof(ScadaProject).Assembly);

    [Fact]
    public void Application_does_not_depend_on_infrastructure() =>
        AssertNoForbiddenReferences(typeof(IAccessControlAuditPort).Assembly);

    [Fact]
    public void Domain_does_not_reference_outer_layers()
    {
        var references = ReferenceNames(typeof(ScadaProject).Assembly);
        Assert.DoesNotContain(references, name => name.StartsWith("ScadaLattice.", StringComparison.Ordinal));
    }

    private static void AssertNoForbiddenReferences(Assembly assembly)
    {
        var offending = ReferenceNames(assembly)
            .Where(name => ForbiddenPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToArray();
        Assert.True(offending.Length == 0,
            $"{assembly.GetName().Name} must not reference: {string.Join(", ", offending)}");
    }

    private static string[] ReferenceNames(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? "").ToArray();
}
