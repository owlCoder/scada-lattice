using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.AccessControl;

// Registration extensions conventionally live here, so Program.cs needs no extra using.
namespace Microsoft.Extensions.DependencyInjection;

public static class AuthorizationServiceCollectionExtensions
{
    /// <summary>
    /// Registers SC-12 authorization: a <c>perm:*</c> policy for every <see cref="Permission"/>, the handler that
    /// decides them per project, the SC-01 project port, and a fallback policy, so an endpoint without any
    /// authorization attribute still requires a signed-in user. Public endpoints must say [AllowAnonymous].
    /// Call it after the other registrations, so it can replace the SC-01 development authorization stub.
    /// </summary>
    public static IServiceCollection AddScadaAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ProjectAuthorizer>();

        // Replaces the SC-01 allow-all development stub in every environment, wherever it was registered.
        services.RemoveAll<IProjectAuthorizationPort>();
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
