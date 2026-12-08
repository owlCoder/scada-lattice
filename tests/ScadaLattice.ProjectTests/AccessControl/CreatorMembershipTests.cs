using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>The author of a new project becomes its administrator, with the real port and in-memory storage.</summary>
public sealed class CreatorMembershipTests
{
    private sealed record Caller(string? UserId) : ICurrentUser;

    private sealed class Correlation : ICorrelationContext
    {
        public string CorrelationId => "creator-membership-1";
    }

    private static async Task<ServiceProvider> BuildAsync(string userId)
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
        services.AddSingleton<IProjectAuditPort, DevelopmentProjectAuditPort>();
        services.AddSingleton<ICorrelationContext, Correlation>();
        services.AddSingleton<ICurrentUser>(new Caller(userId));
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ProjectAuthorizer>();
        services.AddScoped<IProjectAuthorizationPort, ProjectAuthorizationPort>();
        services.AddScoped<CreateProjectHandler>();
        services.AddScoped<GetProjectHandler>();
        var provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(provider);
        return provider;
    }

    [Fact]
    public async Task A_viewer_who_creates_a_project_administers_it_and_can_read_it()
    {
        await using var provider = await BuildAsync("sc12-viewer");
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var created = await services.GetRequiredService<CreateProjectHandler>()
            .HandleAsync(new CreateProjectCommand("Moj projekat", "creator-key-1"));

        var authorizer = services.GetRequiredService<ProjectAuthorizer>();
        Assert.Equal(ProjectAccess.Allowed,
            await authorizer.CheckAsync("sc12-viewer", created.ProjectId, Permission.UserAssignRole));
        var project = await services.GetRequiredService<GetProjectHandler>()
            .HandleAsync(new GetProjectQuery(created.ProjectId));
        Assert.Equal("Moj projekat", project.Name);

        // Being the author of one project gives nothing in the others.
        Assert.Equal(ProjectAccess.NotAMember,
            await authorizer.CheckAsync("sc12-operator", created.ProjectId, Permission.ProjectRead));
        Assert.Equal(ProjectAccess.InsufficientRole,
            await authorizer.CheckAsync("sc12-viewer", ProjectAccessDemoSeed.ProjectA, Permission.UserAssignRole));
    }

    [Fact]
    public async Task An_unknown_account_cannot_leave_a_project_without_an_administrator()
    {
        await using var provider = await BuildAsync("deleted-account");
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var before = (await services.GetRequiredService<IProjectRepository>().ListAsync()).Count;

        await Assert.ThrowsAsync<UnauthenticatedException>(() => services.GetRequiredService<CreateProjectHandler>()
            .HandleAsync(new CreateProjectCommand("Siroce", "creator-key-2")));

        Assert.Equal(before, (await services.GetRequiredService<IProjectRepository>().ListAsync()).Count);
    }
}
