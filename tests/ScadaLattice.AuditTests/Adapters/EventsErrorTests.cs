using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Adapters;

public sealed class EventsErrorTests
{
    [Fact]
    public void Invalid_audit_query_is_a_validation_error_with_its_own_reason_code()
    {
        var (status, response) = ApiExceptionMapper.Map(
            new InvalidAuditQueryException("Page must be 1 or greater."), "req-0001");

        Assert.Equal(400, status);
        Assert.Equal("VALIDATION_ERROR", response.Error.Code);
        Assert.Equal("AUDIT_QUERY_INVALID", response.Error.Details!["reasonCode"]);
        Assert.Equal("Page must be 1 or greater.", response.Error.Message);
        Assert.Equal("req-0001", response.Error.CorrelationId);
    }

    [Theory]
    [InlineData("/api/v1/events", 401, "UNAUTHENTICATED", "Authentication is required.")]
    [InlineData("/api/v1/events", 403, "FORBIDDEN", "You do not have permission to perform this operation.")]
    [InlineData("/api/v1/events/unknown", 404, "NOT_FOUND", "The requested resource was not found.")]
    [InlineData("/api/v1/projects/unknown", 404, "NOT_FOUND", "Project was not found.")]
    public async Task Empty_error_response_gets_the_shared_body(string path, int status, string code, string message)
    {
        var (context, body) = await HandleAsync(path, status);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal("req-0001", context.Response.Headers["X-Correlation-ID"]);
        var error = JsonDocument.Parse(body).RootElement.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(message, error.GetProperty("message").GetString());
        Assert.Equal("req-0001", error.GetProperty("correlationId").GetString());
    }

    [Theory]
    [InlineData("/api/v1/eventsarchive")]
    [InlineData("/swagger")]
    public async Task Other_paths_are_left_alone(string path)
    {
        var (_, body) = await HandleAsync(path, 404);

        Assert.Empty(body);
    }

    private static async Task<(HttpContext Context, byte[] Body)> HandleAsync(string path, int status)
    {
        await using var services = new ServiceCollection()
            .AddSingleton<ICorrelationContext, CorrelationStub>()
            .BuildServiceProvider();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Path = path;
        context.Response.StatusCode = status;
        context.Response.Body = body;

        await ApiStatusCodePages.HandleAsync(
            new StatusCodeContext(context, new StatusCodePagesOptions(), _ => Task.CompletedTask));

        return (context, body.ToArray());
    }

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "req-0001";
    }
}
