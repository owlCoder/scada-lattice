using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ApiExceptionHandlerTests
{
    private const string CorrelationId = "request-handler-1";
    private readonly ApiExceptionHandler _handler = new();

    [Fact]
    public async Task Writes_mapped_status_json_content_type_and_matching_correlation_identifiers()
    {
        using var response = new ResponseContext();

        var handled = await _handler.TryHandleAsync(
            response.Context, new ForbiddenException(), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(403, response.Context.Response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Context.Response.ContentType);
        Assert.Equal(CorrelationId, response.Context.TraceIdentifier);
        Assert.Equal(CorrelationId, response.Context.Response.Headers["X-Correlation-ID"].ToString());
        using var document = await response.ReadJsonAsync();
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("FORBIDDEN", error.GetProperty("code").GetString());
        Assert.Equal(CorrelationId, error.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Writes_structured_name_validation_details()
    {
        using var response = new ResponseContext();

        await _handler.TryHandleAsync(
            response.Context, new InvalidProjectNameException(ProjectNameViolation.Missing, null),
            CancellationToken.None);

        Assert.Equal(400, response.Context.Response.StatusCode);
        using var document = await response.ReadJsonAsync();
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("code").GetString());
        var messages = error.GetProperty("details").GetProperty("name");
        Assert.Equal(1, messages.GetArrayLength());
        Assert.False(string.IsNullOrWhiteSpace(messages[0].GetString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Generates_a_missing_identifier_and_uses_it_in_header_and_body(string initialIdentifier)
    {
        using var response = new ResponseContext();
        response.Context.TraceIdentifier = initialIdentifier;

        await _handler.TryHandleAsync(
            response.Context, new UnauthenticatedException(), CancellationToken.None);

        var generated = response.Context.TraceIdentifier;
        Assert.False(string.IsNullOrWhiteSpace(generated));
        Assert.Equal(generated, response.Context.Response.Headers["X-Correlation-ID"].ToString());
        using var document = await response.ReadJsonAsync();
        Assert.Equal(generated, document.RootElement.GetProperty("error").GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task Replaces_stale_body_status_and_headers_before_writing_the_error()
    {
        using var response = new ResponseContext();
        var httpResponse = response.Context.Response;
        httpResponse.StatusCode = 201;
        httpResponse.ContentType = "text/plain";
        var oldBody = Encoding.UTF8.GetBytes("private stale response");
        httpResponse.ContentLength = oldBody.Length;
        httpResponse.Headers["Location"] = "/private/project";
        await response.Body.WriteAsync(oldBody);

        await _handler.TryHandleAsync(response.Context, new ForbiddenException(), CancellationToken.None);

        Assert.Equal(403, httpResponse.StatusCode);
        Assert.False(httpResponse.Headers.ContainsKey("Location"));
        Assert.Null(httpResponse.ContentLength);
        Assert.Equal("application/json; charset=utf-8", httpResponse.ContentType);
        using var document = await response.ReadJsonAsync();
        Assert.DoesNotContain("private stale response", document.RootElement.GetRawText());
        Assert.Equal("FORBIDDEN", document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Does_not_modify_a_response_that_has_already_started()
    {
        using var response = new ResponseContext();
        var feature = new StartedResponseFeature { StatusCode = 202, Body = response.Body };
        feature.Headers["X-Existing"] = "keep";
        response.Context.Features.Set<IHttpResponseFeature>(feature);
        var originalBody = Encoding.UTF8.GetBytes("already sent");
        await response.Body.WriteAsync(originalBody);

        var handled = await _handler.TryHandleAsync(
            response.Context, new ForbiddenException(), CancellationToken.None);

        Assert.False(handled);
        Assert.Equal(202, feature.StatusCode);
        Assert.Equal("keep", feature.Headers["X-Existing"].ToString());
        Assert.False(feature.Headers.ContainsKey("X-Correlation-ID"));
        Assert.Equal(originalBody, response.Body.ToArray());
    }

    [Fact]
    public async Task Client_cancellation_returns_499_without_writing_a_json_body()
    {
        using var response = new ResponseContext();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        response.Context.RequestAborted = cancellation.Token;

        var handled = await _handler.TryHandleAsync(
            response.Context, new OperationCanceledException(cancellation.Token), cancellation.Token);

        Assert.True(handled);
        Assert.Equal(499, response.Context.Response.StatusCode);
        Assert.Equal(0L, response.Body.Length);
        Assert.Null(response.Context.Response.ContentType);
    }

    [Fact]
    public async Task Cancellation_without_client_disconnect_is_not_reported_as_499()
    {
        using var response = new ResponseContext();

        var handled = await _handler.TryHandleAsync(
            response.Context, new OperationCanceledException(), CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(500, response.Context.Response.StatusCode);
        using var document = await response.ReadJsonAsync();
        Assert.Equal("INTERNAL_ERROR", document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Unexpected_exception_is_not_exposed_in_the_http_body()
    {
        using var response = new ResponseContext();
        var exception = new InvalidOperationException(@"Password=secret-value; C:\private\settings.json");

        await _handler.TryHandleAsync(response.Context, exception, CancellationToken.None);

        Assert.Equal(500, response.Context.Response.StatusCode);
        var body = Encoding.UTF8.GetString(response.Body.ToArray());
        Assert.DoesNotContain("secret-value", body);
        Assert.DoesNotContain("settings.json", body);
        Assert.DoesNotContain("InvalidOperationException", body);
        using var document = await response.ReadJsonAsync();
        Assert.Equal("INTERNAL_ERROR", document.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public override bool HasStarted => true;
    }

    private sealed class ResponseContext : IDisposable
    {
        private readonly ServiceProvider _services = new ServiceCollection().AddOptions().BuildServiceProvider();

        public MemoryStream Body { get; } = new();
        public DefaultHttpContext Context { get; }

        public ResponseContext()
        {
            Context = new DefaultHttpContext
            {
                RequestServices = _services,
                TraceIdentifier = CorrelationId
            };
            Context.Response.Body = Body;
        }

        public Task<JsonDocument> ReadJsonAsync()
        {
            Body.Position = 0;
            return JsonDocument.ParseAsync(Body);
        }

        public void Dispose()
        {
            Body.Dispose();
            _services.Dispose();
        }
    }
}
