using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>
/// Specification 9.2: every operation is checked on the server, and no function may exist without a server-side
/// check. This test starts the real application and fails when an endpoint has no protection.
/// An endpoint is protected when it has a perm:* policy, or when it is on one of the two lists below with a reason.
/// </summary>
public sealed class EndpointProtectionTests : IDisposable
{
    /// <summary>Open without a token. Adding an entry needs a reason that holds up in a security review.</summary>
    private static readonly Dictionary<string, string> Public = new()
    {
        ["POST api/v1/auth/login"] = "Signing in cannot require a token.",
    };

    /// <summary>
    /// Signed-in endpoints whose use case checks the project itself (SC-01 through IProjectAuthorizationPort).
    /// New endpoints should use a perm:* policy instead of joining this list.
    /// </summary>
    private static readonly Dictionary<string, string> CheckedInUseCase = new()
    {
        ["POST api/v1/projects"] = "CreateProjectHandler: ProjectAction.Create, any signed-in user.",
        ["GET api/v1/projects"] = "ListProjectsHandler: returns only projects that pass ProjectAction.Read.",
        ["GET api/v1/projects/{id:guid}"] = "GetProjectHandler: ProjectAction.Read.",
        ["POST api/v1/projects/{id:guid}/copy"] = "CopyProjectHandler: ProjectAction.Read, Copy and Create.",
        ["GET api/v1/projects/{id:guid}/export"] = "ExportProjectHandler: ProjectAction.Read and Export.",
        ["POST api/v1/projects/import"] = "ImportProjectHandler: ProjectAction.Import and Create.",
        ["GET api/v1/projects/{id:guid}/me"] = "GetProjectAccessHandler: membership in the project, else 404.",
        ["GET api/v1/simulators/definitions"] = "SimulatorAccess.RequireUser: the catalog is not project data, any signed-in user.",
        ["POST api/v1/simulators/instances"] = "AuditedRegisterInstanceHandler: SimulatorAccess.RequireProjectAsync (ProjectAction.Read).",
        ["GET api/v1/simulators/instances"] = "SimulatorsController: SimulatorAccess.RequireProjectAsync (ProjectAction.Read).",
        ["DELETE api/v1/simulators/instances/{instanceId:guid}"] = "AuditedRemoveInstanceHandler: SimulatorAccess.RequireProjectAsync (ProjectAction.Read).",
        ["GET api/v1/events"] = "SearchAuditEventsHandler: ProjectAction.Read on the projectId query parameter.",
        ["POST api/v1/instances/{id:guid}/start"] = "LifecycleHandler: ILifecycleAuthorizationPort on the projectId query parameter (SC-03).",
        ["POST api/v1/instances/{id:guid}/pause"] = "LifecycleHandler: ILifecycleAuthorizationPort on the projectId query parameter (SC-03).",
        ["POST api/v1/instances/{id:guid}/resume"] = "LifecycleHandler: ILifecycleAuthorizationPort on the projectId query parameter (SC-03).",
        ["POST api/v1/instances/{id:guid}/stop"] = "LifecycleHandler: ILifecycleAuthorizationPort on the projectId query parameter (SC-03).",
        ["POST api/v1/instances/{id:guid}/reset"] = "LifecycleHandler: ILifecycleAuthorizationPort on the projectId query parameter (SC-03).",
    };

    private readonly WebApplicationFactory<Program> _factory = new();

    public void Dispose() => _factory.Dispose();

    private IReadOnlyList<RouteEndpoint> AppEndpoints() =>
        _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

    private static IEnumerable<string> Keys(RouteEndpoint endpoint) =>
        (endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["ANY"])
        .Select(method => $"{method} {endpoint.RoutePattern.RawText}");

    private static IEnumerable<string> PermissionPolicies(Endpoint endpoint) =>
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
            .Select(data => data.Policy)
            .OfType<string>()
            .Where(policy => policy.StartsWith(PolicyNames.Prefix, StringComparison.Ordinal));

    /// <summary>Every problem found, one line per endpoint, so a failure says exactly what to fix.</summary>
    private static List<string> Problems(IEnumerable<RouteEndpoint> endpoints)
    {
        var problems = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var anonymous = endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null;
            var permissionPolicy = PermissionPolicies(endpoint).Any();
            foreach (var key in Keys(endpoint))
            {
                if (anonymous && !Public.ContainsKey(key))
                {
                    problems.Add($"{key}: [AllowAnonymous] but not on the Public list");
                }
                else if (!anonymous && !permissionPolicy && !Public.ContainsKey(key) && !CheckedInUseCase.ContainsKey(key))
                {
                    problems.Add($"{key}: no perm:* policy (add [Authorize(Policy = \"perm:...\")])");
                }
                else if (Public.ContainsKey(key) && !anonymous)
                {
                    problems.Add($"{key}: on the Public list but not [AllowAnonymous]");
                }
            }
        }

        return problems;
    }

    [Fact]
    public void Every_endpoint_has_a_permission_policy_or_a_listed_reason()
    {
        Assert.Empty(Problems(AppEndpoints()));
    }

    [Fact]
    public void The_lists_name_only_endpoints_that_exist()
    {
        var existing = AppEndpoints().SelectMany(Keys).ToHashSet();

        Assert.Empty(Public.Keys.Concat(CheckedInUseCase.Keys).Where(key => !existing.Contains(key)));
    }

    [Fact]
    public async Task Every_permission_policy_used_by_an_endpoint_is_registered()
    {
        var policies = _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var unknown = new List<string>();
        foreach (var name in AppEndpoints().SelectMany(PermissionPolicies).Distinct())
        {
            if (await policies.GetPolicyAsync(name) is null)
            {
                unknown.Add(name);
            }
        }

        Assert.Empty(unknown);
        foreach (var permission in Enum.GetValues<Permission>())
        {
            Assert.NotNull(await policies.GetPolicyAsync(PolicyNames.For(permission)));
        }
    }

    [Fact]
    public async Task An_endpoint_without_attributes_requires_a_signed_in_user()
    {
        var fallback = await _factory.Services.GetRequiredService<IAuthorizationPolicyProvider>().GetFallbackPolicyAsync();

        Assert.NotNull(fallback);
        Assert.Contains(fallback.Requirements, requirement => requirement is
            Microsoft.AspNetCore.Authorization.Infrastructure.DenyAnonymousAuthorizationRequirement);
    }

    [Fact]
    public void The_check_reports_an_unprotected_and_an_unlisted_public_endpoint()
    {
        static RouteEndpoint Endpoint(string method, string route, params object[] metadata) =>
            new(_ => Task.CompletedTask, RoutePatternFactory.Parse(route), 0,
                new EndpointMetadataCollection([new HttpMethodMetadata([method]), .. metadata]), route);

        var problems = Problems(
        [
            Endpoint("POST", "api/v1/projects/{projectId:guid}/forgotten"),
            Endpoint("GET", "api/v1/debug", new AllowAnonymousAttribute()),
            Endpoint("POST", "api/v1/projects/{projectId:guid}/commands",
                new AuthorizeAttribute(PolicyNames.For(Permission.CommandExecute))),
        ]);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, line => line.StartsWith("POST api/v1/projects/{projectId:guid}/forgotten:"));
        Assert.Contains(problems, line => line.StartsWith("GET api/v1/debug:"));
    }
}
