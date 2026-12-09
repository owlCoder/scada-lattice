namespace ScadaLattice.Domain.Audit;

/// <summary>
/// What kind of action an audit event describes. The category follows the action, not the outcome:
/// a denied command is still <see cref="Process"/>.
/// </summary>
public enum AuditCategory
{
    /// <summary>Sign-in and user permissions, for example user.role.assign.</summary>
    Security,

    /// <summary>A change to how the system is set up, for example alarm_rule.update or screen.publish.</summary>
    Configuration,

    /// <summary>Something that happens while the controlled process runs, for example command.execute or alarm.ack.</summary>
    Process
}
