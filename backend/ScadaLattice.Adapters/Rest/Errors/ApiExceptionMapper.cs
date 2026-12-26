using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Maps exceptions to public API errors without exposing internal exception messages.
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

            UserNotFoundException => Error(
                StatusCodes.Status404NotFound, "NOT_FOUND",
                "User was not found.", correlationId),

            InvalidProjectRoleException => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "Project role is invalid.", correlationId),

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

            ImportFormatException importFormat => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "The import file does not match the project export format.", correlationId,
                new Dictionary<string, object?>
                {
                    ["reasonCode"] = importFormat.Code,
                    ["errors"] = importFormat.Errors.Select(error => new { path = error.Path, message = error.Message }).ToArray()
                }),

            ImportTooLargeException tooLarge => ImportTooLarge(correlationId, tooLarge.MaxBytes),

            InvalidInstanceException invalidId
                when invalidId.Field is "projectId" or "instanceId" => Error(
                    StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                    "A non-empty identifier is required.", correlationId,
                    new Dictionary<string, object?>
                    {
                        ["domainCode"] = invalidId.Code,
                        [invalidId.Field] = new[]
                        {
                            "A non-empty identifier is required."
                        }
                    }),

            InvalidInstanceException invalidInstance
                when invalidInstance.Field == "expectedStateVersion" => Error(
                    StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                    "Expected state version must be positive.", correlationId,
                    new Dictionary<string, object?>
                    {
                        ["domainCode"] = invalidInstance.Code,
                        ["expectedStateVersion"] = new[]
                        {
                        "Expected state version must be positive."
                        }
                    }),

            InvalidStateTransitionException transition => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "The operation is not allowed in the current instance state.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = transition.Code,
                    ["state"] = transition.State.ToString().ToUpperInvariant(),
                    ["operation"] = transition.Operation
                }),

            StateVersionConflictException conflict => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "Simulator instance state has changed. Refresh the instance and try again.",
                correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = conflict.Code,
                    ["expectedStateVersion"] = conflict.ExpectedStateVersion,
                    ["actualStateVersion"] = conflict.ActualStateVersion
                }),

            InvalidInstanceException invalidInstance => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "The simulator instance request is invalid.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = invalidInstance.Code,
                    ["field"] = invalidInstance.Field,
                    [invalidInstance.Field] = new[] { invalidInstance.Message }
                }),

            DuplicateInstanceNameException duplicateInstance => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "The project already has an instance with this name.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = duplicateInstance.Code,
                    ["name"] = new[] { "The project already has an instance with this name." }
                }),

            SimulatorInstanceNotFoundException instanceNotFound => Error(
                StatusCodes.Status404NotFound, "NOT_FOUND",
                "Simulator instance was not found.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = instanceNotFound.Code }),

            UnsupportedSimulatorSchemaVersionException unsupportedSimulatorSchema => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The schema version is not supported.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = unsupportedSimulatorSchema.Code,
                    ["supportedVersions"] = new[] { unsupportedSimulatorSchema.SupportedVersion }
                }),

            SimulatorException simulatorError => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The operation violates a simulator rule.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = simulatorError.Code }),
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } =>
                ImportTooLarge(correlationId, maxBytes: null),

            ProjectTransferException transferError => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                transferError.Message, correlationId,
                TransferDetails(transferError)),
           
            TagException tagError => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The operation violates a tag rule.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = tagError.Code }),

            // The message names the filter and its rule. It never repeats the submitted value.
            InvalidAuditQueryException invalidAuditQuery => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                invalidAuditQuery.Message, correlationId,
                new Dictionary<string, object?> { ["reasonCode"] = invalidAuditQuery.Code }),

            BadHttpRequestException { StatusCode: StatusCodes.Status400BadRequest } => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "Request format is invalid.", correlationId),

            _ => Error(
                StatusCodes.Status500InternalServerError, "INTERNAL_ERROR",
                "An unexpected error occurred.", correlationId)
        };
    }

    private static (int StatusCode, ApiErrorResponse Response) ImportTooLarge(string correlationId, long? maxBytes)
    {
        var details = new Dictionary<string, object?> { ["reasonCode"] = ImportTooLargeException.ErrorCode };
        if (maxBytes is not null)
        {
            details["maxBytes"] = maxBytes;
        }

        return Error(StatusCodes.Status413PayloadTooLarge, "VALIDATION_ERROR", "The import file is too large.",
            correlationId, details);
    }

    private static IReadOnlyDictionary<string, object?> TransferDetails(ProjectTransferException exception)
    {
        var details = new Dictionary<string, object?> { ["domainCode"] = exception.Code };
        switch (exception)
        {
            case UnsupportedSchemaVersionException unsupported:
                details["supportedVersions"] = unsupported.SupportedVersions.ToArray();
                break;
            case UnknownSectionException unknown:
                details["sectionPath"] = unknown.SectionPath;
                break;
            case ForeignProjectReferenceException foreign:
                details["section"] = foreign.Section;
                break;
            case DanglingReferenceException dangling:
                details["section"] = dangling.Section;
                details["kind"] = dangling.Kind;
                break;
            case SectionInvalidException invalid:
                details["errors"] = invalid.Errors
                    .Select(error => new { section = error.Section, path = error.Path, message = error.Message })
                    .ToArray();
                break;
        }

        return details;
    }

    private static (int StatusCode, ApiErrorResponse Response) Error(
        int statusCode,
        string code,
        string message,
        string correlationId,
        IReadOnlyDictionary<string, object?>? details = null) =>
        (statusCode, new ApiErrorResponse(new ApiError(code, message, correlationId, details)));
}
