using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.ProjectTests.Authentication;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>GET /api/v1/projects/{id}/me: the caller's own role and permissions in one project.</summary>
public sealed class ProjectAccessTests
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private sealed record Caller(string? UserId) : ICurrentUser;

    private static async Task<ServiceProvider> SeededAsync()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        var provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(provider);
        return provider;
    }

    private static async Task<ProjectAccessResult> AccessAsync(ServiceProvider provider, string? userId, Guid projectId)
    {
        await using var scope = provider.CreateAsyncScope();
        var handler = new GetProjectAccessHandler(new Caller(userId),
            scope.ServiceProvider.GetRequiredService<IProjectMembershipRepository>());
        return await handler.HandleAsync(projectId);
    }

    [Theory]
    [InlineData("sc12-viewer", RoleType.Viewer)]
    [InlineData("sc12-operator", RoleType.Operator)]
    [InlineData("sc12-engineer", RoleType.Engineer)]
    [InlineData("sc12-admin", RoleType.Administrator)]
    public async Task Each_role_gets_exactly_the_permissions_of_the_matrix(string userId, RoleType role)
    {
        await using var provider = await SeededAsync();

        var access = await AccessAsync(provider, userId, A);

        Assert.Equal(A, access.ProjectId);
        Assert.Equal(role, access.Role);
        var expected = Enum.GetValues<Permission>().Where(permission => RolePermissions.Allows(role, permission));
        Assert.Equal(expected, access.Permissions);
    }

    [Fact]
    public async Task A_role_in_one_project_does_not_carry_over_to_another()
    {
        await using var provider = await SeededAsync();

        var inA = await AccessAsync(provider, "sc12-operator", A);
        var inB = await AccessAsync(provider, "sc12-operator", B);

        Assert.Contains(Permission.CommandExecute, inA.Permissions);
        Assert.Equal(RoleType.Viewer, inB.Role);
        Assert.Equal([Permission.ProjectRead], inB.Permissions);
    }

    [Fact]
    public async Task A_non_member_and_a_missing_project_look_the_same()
    {
        await using var provider = await SeededAsync();

        var notMember = await Assert.ThrowsAsync<ProjectNotFoundException>(() => AccessAsync(provider, "sc12-viewer", B));
        var missing = await Assert.ThrowsAsync<ProjectNotFoundException>(() => AccessAsync(provider, "sc12-viewer", Guid.NewGuid()));
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => AccessAsync(provider, "sc12-viewer", Guid.Empty));

        Assert.Equal(notMember.GetType(), missing.GetType());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Nobody_signed_in_is_unauthenticated(string? userId)
    {
        await using var provider = await SeededAsync();

        await Assert.ThrowsAsync<UnauthenticatedException>(() => AccessAsync(provider, userId, A));
    }

    [Fact]
    public async Task Http_returns_the_role_of_the_token_owner_and_refuses_others()
    {
        await using var host = await AuthHttpTests.TestHost.StartAsync(
            services =>
            {
                services.AddInMemoryProjectRepository();
                services.AddScoped<GetProjectAccessHandler>();
            },
            async provider =>
            {
                await ProjectAccessDemoSeed.SeedAsync(provider);
                var hashing = provider.GetRequiredService<IPasswordHashing>();
                await provider.GetRequiredService<ICredentialStore>()
                    .SetPasswordHashAsync("sc12-viewer", hashing.Hash(AuthHttpTests.Password));
            });
        var operatorToken = await host.LoginForTokenAsync("sc12-operator", AuthHttpTests.Password);
        var viewerToken = await host.LoginForTokenAsync("sc12-viewer", AuthHttpTests.Password);

        using (var response = await host.GetAsync($"/api/v1/projects/{A}/me", operatorToken))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal(A, body.RootElement.GetProperty("projectId").GetGuid());
            Assert.Equal("Operator", body.RootElement.GetProperty("role").GetString());
            Assert.Equal(["ProjectRead", "CommandExecute", "AlarmAck"],
                body.RootElement.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()!));
        }

        using (var response = await host.GetAsync($"/api/v1/projects/{A}/me", viewerToken))
        {
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("Viewer", body.RootElement.GetProperty("role").GetString());
            Assert.Equal(["ProjectRead"],
                body.RootElement.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()!));
        }

        using (var response = await host.GetAsync($"/api/v1/projects/{B}/me", viewerToken))
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains("NOT_FOUND", await response.Content.ReadAsStringAsync());
        }

        using (var response = await host.GetAsync($"/api/v1/projects/{A}/me", token: null))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Contains("UNAUTHENTICATED", await response.Content.ReadAsStringAsync());
        }
    }
}
