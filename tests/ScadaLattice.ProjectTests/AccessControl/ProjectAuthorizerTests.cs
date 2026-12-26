using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>
/// ProjectAuthorizer and the SC-01 port over the demo memberships:
/// project A has every role, in project B the engineer is administrator and the operator is a viewer.
/// </summary>
public sealed class ProjectAuthorizerTests : IAsyncLifetime
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private ServiceProvider _provider = null!;
    private ProjectAuthorizer _authorizer = null!;
    private ProjectAuthorizationPort _port = null!;

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddInMemoryProjectRepository();
        _provider = services.BuildServiceProvider(validateScopes: true);
        await ProjectAccessDemoSeed.SeedAsync(_provider);

        _authorizer = new ProjectAuthorizer(_provider.GetRequiredService<IProjectMembershipRepository>());
        _port = new ProjectAuthorizationPort(_authorizer);
    }

    public async Task DisposeAsync() => await _provider.DisposeAsync();

    public static TheoryData<string, RoleType, Permission> EveryRoleAndPermission()
    {
        var data = new TheoryData<string, RoleType, Permission>();
        (string, RoleType)[] members =
        [
            ("sc12-viewer", RoleType.Viewer), ("sc12-operator", RoleType.Operator),
            ("sc12-engineer", RoleType.Engineer), ("sc12-admin", RoleType.Administrator)
        ];
        foreach (var (userId, role) in members)
        {
            foreach (var permission in Enum.GetValues<Permission>())
            {
                data.Add(userId, role, permission);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(EveryRoleAndPermission))]
    public async Task A_member_gets_what_the_matrix_says(string userId, RoleType role, Permission permission)
    {
        var expected = RolePermissions.Allows(role, permission) ? ProjectAccess.Allowed : ProjectAccess.InsufficientRole;

        Assert.Equal(expected, await _authorizer.CheckAsync(userId, A, permission));
    }

    [Fact]
    public async Task A_non_member_is_not_a_member_for_every_permission()
    {
        foreach (var permission in Enum.GetValues<Permission>())
        {
            Assert.Equal(ProjectAccess.NotAMember, await _authorizer.CheckAsync("sc12-viewer", B, permission));
            Assert.Equal(ProjectAccess.NotAMember, await _authorizer.CheckAsync("nobody", A, permission));
        }
    }

    [Fact]
    public async Task A_missing_or_empty_project_looks_like_a_non_membership()
    {
        Assert.Equal(ProjectAccess.NotAMember, await _authorizer.CheckAsync("sc12-admin", Guid.NewGuid(), Permission.ProjectRead));
        Assert.Equal(ProjectAccess.NotAMember, await _authorizer.CheckAsync("sc12-admin", Guid.Empty, Permission.ProjectRead));
    }

    [Fact]
    public async Task The_same_user_has_a_different_role_in_each_project()
    {
        Assert.Equal(ProjectAccess.Allowed, await _authorizer.CheckAsync("sc12-operator", A, Permission.CommandExecute));
        Assert.Equal(ProjectAccess.InsufficientRole, await _authorizer.CheckAsync("sc12-operator", B, Permission.CommandExecute));
    }

    [Fact]
    public async Task A_role_change_applies_to_the_next_check()
    {
        var memberships = _provider.GetRequiredService<IProjectMembershipRepository>();
        Assert.Equal(ProjectAccess.Allowed, await _authorizer.CheckAsync("sc12-operator", A, Permission.CommandExecute));

        await memberships.AssignRoleAsync(new ProjectMembership("sc12-operator", A, RoleType.Viewer));
        Assert.Equal(ProjectAccess.InsufficientRole, await _authorizer.CheckAsync("sc12-operator", A, Permission.CommandExecute));

        await memberships.RemoveAsync("sc12-operator", A);
        Assert.Equal(ProjectAccess.NotAMember, await _authorizer.CheckAsync("sc12-operator", A, Permission.ProjectRead));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_missing_user_is_a_programming_error(string? userId)
    {
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _authorizer.CheckAsync(userId!, A, Permission.ProjectRead));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => _port.IsAllowedAsync(userId!, ProjectAction.Read, A));
    }

    [Theory]
    [InlineData(ProjectAction.Create)]
    [InlineData(ProjectAction.Import)]
    public async Task Any_signed_in_user_may_create_or_import_a_project(ProjectAction action)
    {
        Assert.True(await _port.IsAllowedAsync("nobody", action, null));
        Assert.True(await _port.IsAllowedAsync("sc12-viewer", action, null));
    }

    [Theory]
    [InlineData("sc12-viewer", true)]
    [InlineData("sc12-operator", true)]
    [InlineData("sc12-engineer", true)]
    [InlineData("sc12-admin", true)]
    [InlineData("nobody", false)]
    public async Task Every_member_may_read_the_project(string userId, bool expected)
    {
        Assert.Equal(expected, await _port.IsAllowedAsync(userId, ProjectAction.Read, A));
    }

    [Theory]
    [InlineData("sc12-viewer", false)]
    [InlineData("sc12-operator", false)]
    [InlineData("sc12-engineer", false)]
    [InlineData("sc12-admin", true)]
    public async Task Only_an_administrator_may_export_or_copy(string userId, bool expected)
    {
        Assert.Equal(expected, await _port.IsAllowedAsync(userId, ProjectAction.Export, A));
        Assert.Equal(expected, await _port.IsAllowedAsync(userId, ProjectAction.Copy, A));
    }

    [Fact]
    public async Task Export_follows_the_role_in_the_target_project()
    {
        // sc12-engineer is an engineer in A, but the administrator of B.
        Assert.False(await _port.IsAllowedAsync("sc12-engineer", ProjectAction.Export, A));
        Assert.True(await _port.IsAllowedAsync("sc12-engineer", ProjectAction.Export, B));
    }

    [Fact]
    public async Task A_project_action_without_a_project_is_denied()
    {
        Assert.False(await _port.IsAllowedAsync("sc12-admin", ProjectAction.Read, null));
        Assert.False(await _port.IsAllowedAsync("sc12-admin", ProjectAction.Export, null));
    }

    [Fact]
    public async Task An_unmapped_action_is_denied()
    {
        Assert.False(await _port.IsAllowedAsync("sc12-admin", (ProjectAction)999, A));
    }
}
