namespace ScadaLattice.Domain.AccessControl;

public enum Permission
{
    ProjectRead = 1,
    CommandExecute,
    AlarmAck,
    ScreenEdit,
    ModelConfigure,
    TagConfigure,
    AlarmRuleConfigure,
    ProjectAdminister,
    UserAssignRole,
    ProjectMemberRemove
}
