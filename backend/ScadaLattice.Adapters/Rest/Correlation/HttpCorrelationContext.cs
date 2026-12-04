using ScadaLattice.Application.Abstractions;

namespace ScadaLattice.Adapters.Rest.Correlation;

/// <summary>
/// Exposes the current HTTP request identifier to application use cases.
/// </summary>
public sealed class HttpCorrelationContext : ICorrelationContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpCorrelationContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor
            ?? throw new ArgumentNullException(nameof(httpContextAccessor));
    }

    public string CorrelationId
    {
        get
        {
            var context = _httpContextAccessor.HttpContext
                ?? throw new InvalidOperationException("An active HTTP request is required for correlation.");

            if (string.IsNullOrWhiteSpace(context.TraceIdentifier))
            {
                context.TraceIdentifier = Guid.NewGuid().ToString("N");
            }

            return context.TraceIdentifier;
        }
    }
}
