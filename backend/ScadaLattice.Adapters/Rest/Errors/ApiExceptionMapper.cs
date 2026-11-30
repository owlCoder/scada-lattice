using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Maps exceptions to public SC-01 errors without exposing internal exception messages.
/// </summary>
public static class ApiExceptionMapper
{
    /// <summary>
    /// Resource access must be checked before an operation can produce resource-specific errors.
    /// Request cancellation is handled separately by the HTTP pipeline.
    /// </summary>
    public static (int StatusCode, ApiErrorResponse Response) Map(Exception exception, string correlationId)
    {
        ArgumentNullException.ThrowIfNull(exception);
        ArgumentException.ThrowIfNullOrWhiteSpace(correlationId);

        return exception switch
        {
            UnauthenticatedException => Error(
                StatusCodes.Status401Unauthorized, "UNAUTHENTICATED",
                "Authentication is required.", correlationId),

            ForbiddenException => Error(
                StatusCodes.Status403Forbidden, "FORBIDDEN",
                "You do not have permission to perform this operation.", correlationId),

            DependencyUnavailableException => Error(
                StatusCodes.Status503ServiceUnavailable, "DEPENDENCY_UNAVAILABLE",
                "A service required to complete the operation is unavailable.", correlationId),

            ProjectNotFoundException => Error(
                StatusCodes.Status404NotFound, "NOT_FOUND",
                "Project was not found.", correlationId),

            InvalidProjectNameException invalidName => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "Project name is invalid.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = invalidName.Code,
                    ["name"] = new[] { invalidName.Message }
                }),

            InvalidExternalUserIdException invalidUser => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "User identifier is invalid.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = invalidUser.Code }),

            InvalidIdempotencyKeyException invalidKey => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "A valid Idempotency-Key header is required.", correlationId,
                new Dictionary<string, object?>
                {
                    ["reasonCode"] = invalidKey.Code,
                    ["Idempotency-Key"] = new[] { "A valid idempotency key is required." }
                }),

            IdempotencyConflictException idempotencyConflict => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "The idempotency key has already been used with different request data.", correlationId,
                new Dictionary<string, object?> { ["reasonCode"] = idempotencyConflict.Code }),

            DuplicateProjectNameException duplicate => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "A project with this name already exists.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = duplicate.Code,
                    ["name"] = new[] { "A project with this name already exists." }
                }),

            ProjectVersionConflictException conflict => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "Project configuration has changed. Refresh the project and try again.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = conflict.Code,
                    ["expectedConfigVersion"] = conflict.ExpectedConfigVersion,
                    ["actualConfigVersion"] = conflict.ActualConfigVersion
                }),

            ProjectException domainError => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The operation violates a project rule.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = domainError.Code }),

            BadHttpRequestException { StatusCode: StatusCodes.Status400BadRequest } => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "Request format is invalid.", correlationId),

            _ => Error(
                StatusCodes.Status500InternalServerError, "INTERNAL_ERROR",
                "An unexpected error occurred.", correlationId)
        };
    }

    private static (int StatusCode, ApiErrorResponse Response) Error(
        int statusCode,
        string code,
        string message,
        string correlationId,
        IReadOnlyDictionary<string, object?>? details = null) =>
        (statusCode, new ApiErrorResponse(new ApiError(code, message, correlationId, details)));
}
