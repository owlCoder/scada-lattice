using Microsoft.AspNetCore.Authorization;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Adapters.Rest.Authorization;

public static class AuthorizationServiceCollectionExtensions
{
    /// <summary>
    /// Registers SC-12 authorization: a <c>perm:*</c> policy for every <see cref="Permission"/>, the handler that
    /// decides them per project, the SC-01 project port, and a fallback policy, so an endpoint without any
    /// authorization attribute still requires a signed-in user. Public endpoints must say [AllowAnonymous].
    /// </summary>
    public static IServiceCollection AddScadaAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ProjectAuthorizer>();
        services.AddScoped<IProjectAuthorizationPort, ProjectAuthorizationPort>();
        services.AddScoped<IAuthorizationHandler, ProjectPermissionHandler>();
        services.AddSingleton<IAuthorizationMiddlewareResultHandler, ProjectAuthorizationResultHandler>();

        services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();

            // One policy per permission, so no permission can be left without one.
            foreach (var permission in Enum.GetValues<Permission>())
            {
                options.AddPolicy(PolicyNames.For(permission), policy => policy
                    .RequireAuthenticatedUser()
                    .AddRequirements(new ProjectPermissionRequirement(permission)));
            }
        });

        return services;
    }
}
