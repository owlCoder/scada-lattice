using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Adapters.Rest.Authorization;

/// <summary>Name of the policy that requires one project permission, e.g. <c>perm:CommandExecute</c>.</summary>
public static class PolicyNames
{
    public const string Prefix = "perm:";

    public static string For(Permission permission) => Prefix + permission;
}

/// <summary>Reasons the permission handler gives when it denies a request. They decide 404 or 403.</summary>
public static class AuthzFailure
{
    /// <summary>The caller has no role in the project, or it does not exist. Answered with 404.</summary>
    public const string NotAMember = "NOT_A_MEMBER";

    /// <summary>The route does not name a project. Answered with 404.</summary>
    public const string ProjectUnresolved = "PROJECT_UNRESOLVED";

    /// <summary>The caller is a member, but the role lacks the permission. Answered with 403.</summary>
    public const string InsufficientRole = "ROLE_INSUFFICIENT";
}

/// <summary>Keys of the values the permission handler leaves in HttpContext.Items, for the audit record.</summary>
public static class AuthzItems
{
    /// <summary>Guid of the project the request targets.</summary>
    public const string ProjectId = "authz.projectId";

    /// <summary>The <see cref="Domain.AccessControl.Permission"/> the endpoint requires.</summary>
    public const string Permission = "authz.permission";
}
