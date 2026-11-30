namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Shared error response envelope for SC-01 endpoints (specification section 7.2).
/// </summary>
public sealed record ApiErrorResponse(ApiError Error);

/// <summary>
/// Public error information, independent of the exception that caused it.
/// </summary>
/// <param name="Code">Stable error code.</param>
/// <param name="Message">Safe user-facing message without internal exception details or secrets.</param>
/// <param name="CorrelationId">Identifier linking the request, response, and audit events.</param>
/// <param name="Details">Optional structured details, such as field validation errors.</param>
public sealed record ApiError(
    string Code,
    string Message,
    string CorrelationId,
    IReadOnlyDictionary<string, object?>? Details = null);
