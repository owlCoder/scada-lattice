using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;

namespace ScadaLattice.ProjectTests.Authentication;

public sealed class DevelopmentCredentialSeedTests
{
    private static async Task<ServiceProvider> SeededServicesAsync()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        services.AddSingleton<ICredentialStore, InMemoryCredentialStore>();
        services.AddSingleton<IPasswordHashing, IdentityPasswordHashing>();
        var provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(provider);
        return provider;
    }

    [Fact]
    public async Task Every_seeded_credential_belongs_to_a_demo_member()
    {
        await using var provider = await SeededServicesAsync();
        var memberships = provider.GetRequiredService<IProjectMembershipRepository>();

        foreach (var userId in DevelopmentCredentialSeed.DemoUserIds)
        {
            Assert.NotNull(await memberships.GetRoleAsync(userId, ProjectAccessDemoSeed.ProjectA));
        }
    }

    [Fact]
    public async Task Seed_sets_passwords_once_and_keeps_later_changes()
    {
        await using var provider = await SeededServicesAsync();
        var store = provider.GetRequiredService<ICredentialStore>();
        var hashing = provider.GetRequiredService<IPasswordHashing>();

        Assert.Equal(4, await DevelopmentCredentialSeed.SeedAsync(provider, "first"));
        Assert.True(hashing.Verify(await store.GetPasswordHashAsync("sc12-viewer"), "first"));

        await store.SetPasswordHashAsync("sc12-viewer", hashing.Hash("changed"));
        Assert.Equal(0, await DevelopmentCredentialSeed.SeedAsync(provider, "second"));
        Assert.True(hashing.Verify(await store.GetPasswordHashAsync("sc12-viewer"), "changed"));
    }
}
