using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ScadaLattice.Application.Abstractions;

namespace ScadaLattice.Adapters.Rest.Errors;

/// <summary>
/// Uses the shared error contract for automatic MVC model-validation failures.
/// </summary>
public sealed class ConfigureApiBehaviorOptions : IConfigureOptions<ApiBehaviorOptions>
{
    public void Configure(ApiBehaviorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // Empty MVC errors are formatted by ApiStatusCodePages, not the default ProblemDetails mapper.
        options.SuppressMapClientErrors = true;

        options.InvalidModelStateResponseFactory = actionContext =>
        {
            var httpContext = actionContext.HttpContext;
            var correlationId = httpContext.RequestServices
                .GetRequiredService<ICorrelationContext>().CorrelationId;
            var details = new Dictionary<string, object?>(StringComparer.Ordinal);

            foreach (var entry in actionContext.ModelState)
            {
                if (entry.Value is null || entry.Value.Errors.Count == 0)
                {
                    continue;
                }

                var field = string.IsNullOrEmpty(entry.Key) ? "$" : entry.Key;
                // Parser and model-binding messages can contain submitted values or internal type details.
                details[field] = new[] { "The supplied value is invalid." };
            }

            var response = new ApiErrorResponse(new ApiError(
                Code: "VALIDATION_ERROR",
                Message: "Request validation failed.",
                CorrelationId: correlationId,
                Details: details));

            httpContext.Response.Headers["X-Correlation-ID"] = correlationId;
            var result = new BadRequestObjectResult(response);
            result.ContentTypes.Add("application/json");
            return result;
        };
    }
}
