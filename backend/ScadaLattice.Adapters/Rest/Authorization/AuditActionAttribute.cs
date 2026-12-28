namespace ScadaLattice.Adapters.Rest.Authorization;

/// <summary>
/// Names the audit action recorded when a <c>perm:*</c> policy denies this endpoint, for example
/// <c>[AuditAction("screen.publish")]</c>. Without it the action is derived from the permission
/// (<see cref="Application.AccessControl.PermissionAuditActions"/>). The name must be lowercase area.verb,
/// as in docs/architecture/audit-model.md. Minimal APIs add it with <c>.WithMetadata(new AuditActionAttribute(...))</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class AuditActionAttribute : Attribute
{
    public AuditActionAttribute(string action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        Action = action;
    }

    public string Action { get; }
}
