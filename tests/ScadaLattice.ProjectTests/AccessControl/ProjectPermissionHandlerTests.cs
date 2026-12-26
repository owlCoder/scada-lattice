using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>What the handler decides and what it leaves for the audit record, without an HTTP server.</summary>
public sealed class ProjectPermissionHandlerTests : IAsyncLifetime
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private ServiceProvider _provider = null!;

    private sealed record Caller(string? UserId) : ICurrentUser;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        _provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(_provider);
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    private async Task<(AuthorizationHandlerContext Context, HttpContext Http)> HandleAsync(
        string? userId, object? projectRouteValue, Permission permission = Permission.CommandExecute)
    {
        var http = new DefaultHttpContext();
        if (projectRouteValue is not null)
        {
            http.Request.RouteValues[ProjectPermissionHandler.ProjectRouteKey] = projectRouteValue;
        }

        var requirement = new ProjectPermissionRequirement(permission);
        var context = new AuthorizationHandlerContext([requirement], new ClaimsPrincipal(), http);
        var handler = new ProjectPermissionHandler(new Caller(userId),
            new ProjectAuthorizer(_provider.GetRequiredService<IProjectMembershipRepository>()));
        await handler.HandleAsync(context);
        return (context, http);
    }

    private static string? Reason(AuthorizationHandlerContext context) =>
        context.FailureReasons.SingleOrDefault()?.Message;

    [Fact]
    public async Task An_allowed_request_succeeds_and_leaves_project_and_permission_for_the_audit()
    {
        var (context, http) = await HandleAsync("sc12-operator", A.ToString());

        Assert.True(context.HasSucceeded);
        Assert.Equal(A, http.Items[AuthzItems.ProjectId]);
        Assert.Equal(Permission.CommandExecute, http.Items[AuthzItems.Permission]);
    }

    [Fact]
    public async Task A_member_without_the_permission_is_denied_with_the_role_reason()
    {
        var (context, http) = await HandleAsync("sc12-viewer", A.ToString());

        Assert.True(context.HasFailed);
        Assert.Equal(AuthzFailure.InsufficientRole, Reason(context));
        Assert.Equal(A, http.Items[AuthzItems.ProjectId]);
    }

    [Fact]
    public async Task A_non_member_is_denied_with_the_not_a_member_reason()
    {
        var (context, _) = await HandleAsync("sc12-viewer", B.ToString());

        Assert.True(context.HasFailed);
        Assert.Equal(AuthzFailure.NotAMember, Reason(context));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task A_route_without_a_valid_project_is_denied_as_unresolved(string? routeValue)
    {
        var (context, http) = await HandleAsync("sc12-admin", routeValue);

        Assert.True(context.HasFailed);
        Assert.Equal(AuthzFailure.ProjectUnresolved, Reason(context));
        Assert.False(http.Items.ContainsKey(AuthzItems.ProjectId));
        Assert.Equal(Permission.CommandExecute, http.Items[AuthzItems.Permission]);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_no_decision_so_the_policy_answers_401()
    {
        var (context, _) = await HandleAsync(null, A.ToString());

        Assert.False(context.HasSucceeded);
        Assert.Empty(context.FailureReasons);
    }
}
