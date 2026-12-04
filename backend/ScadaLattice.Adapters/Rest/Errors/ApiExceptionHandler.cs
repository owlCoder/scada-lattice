using Microsoft.AspNetCore.Diagnostics;

namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Writes the shared SC-01 error response for exceptions raised by the HTTP pipeline.
/// </summary>
public sealed class ApiExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        // An already-started response cannot be replaced with a JSON error.
        if (httpContext.Response.HasStarted)
        {
            return false;
        }

        // A disconnected client cannot receive an error body.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.Clear();
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;
            return true;
        }

        if (string.IsNullOrWhiteSpace(httpContext.TraceIdentifier))
        {
            httpContext.TraceIdentifier = Guid.NewGuid().ToString("N");
        }

        var correlationId = httpContext.TraceIdentifier;
        var mapped = ApiExceptionMapper.Map(exception, correlationId);

        httpContext.Response.Clear();
        httpContext.Response.StatusCode = mapped.StatusCode;
        httpContext.Response.Headers["X-Correlation-ID"] = correlationId;
        await httpContext.Response.WriteAsJsonAsync(mapped.Response, cancellationToken);

        return true;
    }
}
