using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Adapters.Rest.Authorization;

/// <summary>
/// Turns a denial into the right status: 404 when the caller is not a member of the project, so the response
/// does not reveal that it exists; otherwise the default 401 or 403. The JSON body is added by the status code
/// pages.
/// <para>
/// A request a <c>perm:*</c> policy denies never reaches the endpoint, so its audit record is written here, exactly
/// one per denial (agreed with SC-09: whoever denies, records): 401 is DENIED / UNAUTHENTICATED without an actor,
/// 403 is DENIED / FORBIDDEN, and 404 is FAILED / PROJECT_NOT_FOUND. The action comes from the endpoint's
/// <see cref="AuditActionAttribute"/> or from the permission. A denial by the sign-in fallback policy alone is not
/// recorded here: such endpoints check access in their use case, which records it.
/// </para>
/// </summary>
public sealed class ProjectAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        var hidesProject = authorizeResult.Forbidden && HidesProject(authorizeResult.AuthorizationFailure);
        if (authorizeResult.Challenged || authorizeResult.Forbidden)
        {
            await AuditDenialAsync(context, policy, authorizeResult, hidesProject);
        }

        if (hidesProject)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }

    private static async Task AuditDenialAsync(
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult,
        bool hidesProject)
    {
        var requirement = DeniedPermission(policy, authorizeResult.AuthorizationFailure);
        if (requirement is null)
        {
            return;
        }

        var services = context.RequestServices;
        var (outcome, reason, actorId) = authorizeResult.Challenged
            ? (AccessControlAuditOutcomes.Denied, UnauthenticatedException.ErrorCode, (string?)null)
            : hidesProject
                ? (AccessControlAuditOutcomes.Failed, ProjectNotFoundException.ErrorCode, ActorId(services))
                : (AccessControlAuditOutcomes.Denied, ForbiddenException.ErrorCode, ActorId(services));

        var endpoint = context.GetEndpoint();
        var action = endpoint?.Metadata.GetMetadata<AuditActionAttribute>()?.Action
            ?? PermissionAuditActions.For(requirement.Permission);
        var timeProvider = services.GetService<TimeProvider>() ?? TimeProvider.System;

        var auditEvent = new AccessControlAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: action,
            ProjectId: RoutedProjectId(context),
            ResourceId: RoutedResourceId(context, endpoint),
            Outcome: outcome,
            Reason: reason,
            CorrelationId: services.GetRequiredService<ICorrelationContext>().CorrelationId);

        // Written even when the caller has already gone: a denial must not disappear from the audit.
        await services.GetRequiredService<IAccessControlAuditPort>().WriteAsync(auditEvent, CancellationToken.None);
    }

    /// <summary>The permission that was denied, or null when the policy requires no project permission.</summary>
    private static ProjectPermissionRequirement? DeniedPermission(AuthorizationPolicy policy, AuthorizationFailure? failure) =>
        failure?.FailedRequirements.OfType<ProjectPermissionRequirement>().FirstOrDefault()
        ?? policy.Requirements.OfType<ProjectPermissionRequirement>().FirstOrDefault();

    private static string? ActorId(IServiceProvider services) =>
        NormalizeOrNull(services.GetRequiredService<ICurrentUser>().UserId);

    private static Guid? RoutedProjectId(HttpContext context) =>
        Guid.TryParse(context.GetRouteValue(ProjectPermissionHandler.ProjectRouteKey)?.ToString(), out var id)
        && id != Guid.Empty
            ? id
            : null;

    /// <summary>
    /// The last route parameter after the project, such as {userId} or {instanceId}: the resource the request
    /// targets. Null when the route has none or its value is not a valid identifier.
    /// </summary>
    private static string? RoutedResourceId(HttpContext context, Endpoint? endpoint)
    {
        var key = (endpoint as RouteEndpoint)?.RoutePattern.Parameters
            .Select(parameter => parameter.Name)
            .LastOrDefault(name => !string.Equals(name, ProjectPermissionHandler.ProjectRouteKey, StringComparison.OrdinalIgnoreCase));

        return key is null ? null : NormalizeOrNull(context.GetRouteValue(key)?.ToString());
    }

    /// <summary>Trimmed identifier of at most 128 characters, as SC-09 accepts it; otherwise null.</summary>
    private static string? NormalizeOrNull(string? value)
    {
        try
        {
            return ExternalUserIdRules.Normalize(value);
        }
        catch (InvalidExternalUserIdException)
        {
            return null;
        }
    }

    private static bool HidesProject(AuthorizationFailure? failure) =>
        failure?.FailureReasons.Any(reason =>
            reason.Message is AuthzFailure.NotAMember or AuthzFailure.ProjectUnresolved) == true;
}
