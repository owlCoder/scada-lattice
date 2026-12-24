namespace ScadaLattice.Application.AccessControl;

/// <summary>Audit action names recorded by SC-12 (area.action, lower case).</summary>
public static class AccessControlAuditActions
{
    /// <summary>A project role was assigned or changed.</summary>
    public const string UserRoleAssign = "user.role.assign";

    /// <summary>A member was removed from a project.</summary>
    public const string UserMemberRemove = "user.member.remove";

    /// <summary>A sign-in attempt failed. Successful sign-ins are not recorded.</summary>
    public const string AuthLogin = "auth.login";
}

/// <summary>Audit outcomes accepted by SC-09.</summary>
public static class AccessControlAuditOutcomes
{
    public const string Succeeded = "SUCCEEDED";

    /// <summary>401 or 403.</summary>
    public const string Denied = "DENIED";

    /// <summary>400, 404, 409, 422 or 503.</summary>
    public const string Failed = "FAILED";
}

/// <summary>Audit reason codes that do not come from an exception.</summary>
public static class AccessControlAuditReasons
{
    /// <summary>
    /// Same reason for a missing password, an unknown account and a wrong password, so the audit does not
    /// reveal which accounts exist.
    /// </summary>
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
}
