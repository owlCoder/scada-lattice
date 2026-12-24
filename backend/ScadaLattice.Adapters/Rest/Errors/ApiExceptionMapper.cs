using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Datasets;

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

            ImportFormatException importFormat => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                "The import file does not match the project export format.", correlationId,
                new Dictionary<string, object?>
                {
                    ["reasonCode"] = importFormat.Code,
                    ["errors"] = importFormat.Errors.Select(error => new { path = error.Path, message = error.Message }).ToArray()
                }),

            ImportTooLargeException tooLarge => ImportTooLarge(correlationId, tooLarge.MaxBytes),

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

            // SC-11. A request that is malformed is 400; a file or mapping that breaks a dataset rule is 422.
            InvalidDatasetRequestException invalidDataset => Error(
                StatusCodes.Status400BadRequest, "VALIDATION_ERROR",
                invalidDataset.Message, correlationId,
                new Dictionary<string, object?>
                {
                    ["reasonCode"] = invalidDataset.Code,
                    ["field"] = invalidDataset.Field,
                    [invalidDataset.Field] = new[] { invalidDataset.Message }
                }),

            DatasetNotFoundException datasetNotFound => Error(
                StatusCodes.Status404NotFound, "NOT_FOUND",
                "Dataset was not found.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = datasetNotFound.Code }),

            ReplayNotStartedException replayNotStarted => Error(
                StatusCodes.Status404NotFound, "NOT_FOUND",
                "The dataset has not been replayed yet.", correlationId,
                new Dictionary<string, object?> { ["domainCode"] = replayNotStarted.Code }),

            ReplayStateTransitionException replayState => Error(
                StatusCodes.Status409Conflict, "CONFLICT",
                "The replay cannot do this in its current state.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = replayState.Code,
                    ["state"] = replayState.State.ToString().ToUpperInvariant(),
                    ["command"] = replayState.Command.ToString().ToUpperInvariant()
                }),

            DatasetMappingException invalidMapping => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The column mapping does not match the dataset.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = invalidMapping.Code,
                    ["errors"] = invalidMapping.Errors
                        .Select(issue => new { code = issue.Code, column = issue.Column, field = issue.Field, message = issue.Message })
                        .ToArray()
                }),

            DatasetEmptyException emptyDataset => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                "The dataset has no valid rows.", correlationId,
                new Dictionary<string, object?>
                {
                    ["domainCode"] = emptyDataset.Code,
                    // The first issues are enough to see what is wrong; a long file must not make a huge answer.
                    ["rowIssues"] = emptyDataset.RowIssues
                        .Take(100)
                        .Select(issue => new { rowNumber = issue.RowNumber, column = issue.Column, message = issue.Message })
                        .ToArray(),
                    ["rowIssueCount"] = emptyDataset.RowIssues.Count
                }),

            DatasetException datasetError => Error(
                StatusCodes.Status422UnprocessableEntity, "DOMAIN_RULE",
                datasetError.Message, correlationId,
                new Dictionary<string, object?> { ["domainCode"] = datasetError.Code }),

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
