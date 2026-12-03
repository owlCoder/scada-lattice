using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.ProjectTests.AccessControl;

public sealed class RolePermissionsTests
{
    [Theory]
    [InlineData(RoleType.Viewer, new[] { Permission.ProjectRead })]
    [InlineData(RoleType.Operator, new[] { Permission.ProjectRead, Permission.CommandExecute, Permission.AlarmAck })]
    [InlineData(RoleType.Engineer, new[] { Permission.ProjectRead, Permission.ScreenEdit, Permission.ModelConfigure,
        Permission.TagConfigure, Permission.AlarmRuleConfigure })]
    [InlineData(RoleType.Administrator, new[] { Permission.ProjectRead, Permission.ProjectAdminister,
        Permission.UserAssignRole, Permission.ProjectMemberRemove })]
    public void Each_role_has_only_its_project_permissions(RoleType role, Permission[] expected)
    {
        Assert.Equal(expected, Enum.GetValues<Permission>().Where(permission => RolePermissions.Allows(role, permission)));
        Assert.False(RolePermissions.Allows(role, (Permission)999));
    }

    [Fact]
    public void Missing_and_unknown_roles_grant_no_permissions()
    {
        foreach (var permission in Enum.GetValues<Permission>())
        {
            Assert.False(RolePermissions.Allows(null, permission));
            Assert.False(RolePermissions.Allows((RoleType)999, permission));
        }
    }
}
