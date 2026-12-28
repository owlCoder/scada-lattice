using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.ProjectTests.AccessControl;

public sealed class PermissionAuditActionsTests
{
    public static TheoryData<Permission> Permissions() => new(Enum.GetValues<Permission>());

    [Theory]
    [MemberData(nameof(Permissions))]
    public void Every_permission_has_an_action_the_SC09_store_accepts(Permission permission)
    {
        var action = PermissionAuditActions.For(permission);

        var accepted = AuditEvent.Create(Guid.NewGuid(), DateTimeOffset.UtcNow, AuditCategory.Security, action,
            AuditOutcome.Denied, "correlation", reason: "FORBIDDEN");
        Assert.Equal(action, accepted.Action);
    }

    [Fact]
    public void Every_permission_has_its_own_action()
    {
        var actions = Enum.GetValues<Permission>().Select(PermissionAuditActions.For).ToList();

        Assert.Equal(actions.Count, actions.Distinct().Count());
    }

    [Fact]
    public void Membership_permissions_use_the_same_actions_as_the_membership_service()
    {
        Assert.Equal(AccessControlAuditActions.UserRoleAssign, PermissionAuditActions.For(Permission.UserAssignRole));
        Assert.Equal(AccessControlAuditActions.UserMemberRemove, PermissionAuditActions.For(Permission.ProjectMemberRemove));
        Assert.Equal("command.execute", PermissionAuditActions.For(Permission.CommandExecute));
    }
}
