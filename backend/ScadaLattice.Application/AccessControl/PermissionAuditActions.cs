using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// Audit action recorded when a <c>perm:*</c> policy denies a request, derived from the permission the endpoint
/// requires. An endpoint whose permission covers several actions names its own with an audit action attribute.
/// </summary>
public static class PermissionAuditActions
{
    public static string For(Permission permission) => permission switch
    {
        Permission.ProjectRead => "project.read",
        Permission.CommandExecute => "command.execute",
        Permission.AlarmAck => "alarm.ack",
        Permission.ScreenEdit => "screen.edit",
        Permission.ModelConfigure => "model.configure",
        Permission.TagConfigure => "tag.configure",
        Permission.AlarmRuleConfigure => "alarm_rule.configure",
        Permission.ProjectAdminister => "project.administer",
        Permission.UserAssignRole => AccessControlAuditActions.UserRoleAssign,
        Permission.ProjectMemberRemove => AccessControlAuditActions.UserMemberRemove,
        _ => throw new ArgumentOutOfRangeException(nameof(permission), permission, "Unknown permission."),
    };
}
