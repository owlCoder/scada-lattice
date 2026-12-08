using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace ScadaLattice.Adapters.Rest.Authorization;

/// <summary>
/// Turns a denial into the right status: 404 when the caller is not a member of the project, so the response
/// does not reveal that it exists; otherwise the default 401 or 403. The JSON body is added by the status code
/// pages. The audit record of a denial belongs here as well (SC-12, person 4).
/// </summary>
public sealed class ProjectAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden && HidesProject(authorizeResult.AuthorizationFailure))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return _default.HandleAsync(next, context, policy, authorizeResult);
    }

    private static bool HidesProject(AuthorizationFailure? failure) =>
        failure?.FailureReasons.Any(reason =>
            reason.Message is AuthzFailure.NotAMember or AuthzFailure.ProjectUnresolved) == true;
}
