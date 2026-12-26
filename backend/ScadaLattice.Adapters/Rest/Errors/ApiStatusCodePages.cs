
using Microsoft.AspNetCore.Diagnostics;
using ScadaLattice.Application.Abstractions;

namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Supplies the shared API error body when HTTP routing or MVC returns an empty error response.
/// StatusCodePages invokes this only for unstarted error responses without content.
/// </summary>
public static class ApiStatusCodePages
{
    public static Task HandleAsync(StatusCodeContext context)
    {
        var httpContext = context.HttpContext;
        var isProjectRoute = httpContext.Request.Path
            .StartsWithSegments("/api/v1/projects");

        var isInstanceRoute = httpContext.Request.Path
            .StartsWithSegments("/api/v1/instances");

        var isEventsRoute = httpContext.Request.Path
            .StartsWithSegments("/api/v1/events");

        if (!isProjectRoute && !isInstanceRoute && !isEventsRoute)
        {
            return Task.CompletedTask;
        }

        var correlationId = httpContext.RequestServices
            .GetRequiredService<ICorrelationContext>().CorrelationId;

        var (code, message) = httpContext.Response.StatusCode switch
        {
            400 => ("VALIDATION_ERROR", "Request format is invalid."),
            401 => ("UNAUTHENTICATED", "Authentication is required."),
            403 => ("FORBIDDEN", "You do not have permission to perform this operation."),
            404 => ("NOT_FOUND", isProjectRoute
                ? "Project was not found."
                : isInstanceRoute
                    ? "Simulator instance was not found."
                    : "The requested resource was not found."),
            405 => ("METHOD_NOT_ALLOWED", "The HTTP method is not supported for this resource."),
            409 => ("CONFLICT", "The request conflicts with the current resource state."),
            415 => ("UNSUPPORTED_MEDIA_TYPE", "The request content type is not supported. Use application/json."),
            422 => ("DOMAIN_RULE", isInstanceRoute
                ? "The operation violates a simulator instance rule."
                : "The operation violates a project rule."),
            503 => ("DEPENDENCY_UNAVAILABLE", "A service required to complete the operation is unavailable."),
            >= 500 => ("INTERNAL_ERROR", "An unexpected error occurred."),
            _ => ("HTTP_ERROR", "The request could not be completed.")
        };

        // Preserve the original status and headers, including Allow on a 405 response.
        httpContext.Response.Headers["X-Correlation-ID"] = correlationId;
        return httpContext.Response.WriteAsJsonAsync(
            new ApiErrorResponse(new ApiError(code, message, correlationId)),
            httpContext.RequestAborted);
    }
}
