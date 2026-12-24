using System.Collections.Frozen;

namespace ScadaLattice.Domain.AccessControl;

public static class RolePermissions
{
    private static readonly FrozenDictionary<RoleType, FrozenSet<Permission>> Matrix =
        new Dictionary<RoleType, Permission[]>
        {
            [RoleType.Viewer] = [
                Permission.ProjectRead
                ],

            [RoleType.Operator] = [
                Permission.ProjectRead, 
                Permission.CommandExecute, 
                Permission.AlarmAck
                ],

            [RoleType.Engineer] = [
                Permission.ProjectRead,
                Permission.ScreenEdit,
                Permission.ModelConfigure
                ,Permission.TagConfigure,
                Permission.AlarmRuleConfigure
                ],

            [RoleType.Administrator] = [
                Permission.ProjectRead, 
                Permission.ProjectAdminister,
                Permission.UserAssignRole, 
                Permission.ProjectMemberRemove
                ]

        }.ToFrozenDictionary(entry => entry.Key, entry => entry.Value.ToFrozenSet());

    public static bool Allows(RoleType? role, Permission permission) =>
        role.HasValue && Matrix.TryGetValue(role.Value, out var permissions) && permissions.Contains(permission);
}
