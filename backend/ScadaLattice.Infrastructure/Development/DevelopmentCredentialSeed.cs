using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Authentication;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// Gives the SC-12 demo accounts a password in Development. The password comes from configuration
/// (Auth__DemoPassword) and is never stored in the repository.
/// </summary>
public static class DevelopmentCredentialSeed
{
    // Same accounts as ProjectAccessDemoSeed. A test checks that the two lists stay in step.
    public static readonly IReadOnlyList<string> DemoUserIds =
        ["sc12-viewer", "sc12-operator", "sc12-engineer", "sc12-admin"];

    /// <summary>Returns how many accounts received a password.</summary>
    public static async Task<int> SeedAsync(
        IServiceProvider services, string password, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);

        await using var scope = services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ICredentialStore>();
        var hashing = scope.ServiceProvider.GetRequiredService<IPasswordHashing>();

        var seeded = 0;
        foreach (var userId in DemoUserIds)
        {
            // Restarting must keep a password that was changed after the first start.
            if (await store.GetPasswordHashAsync(userId, cancellationToken) is not null)
            {
                continue;
            }

            if (await store.SetPasswordHashAsync(userId, hashing.Hash(password), cancellationToken))
            {
                seeded++;
            }
        }

        return seeded;
    }
}
