using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Exceptions;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class HttpCorrelationContextTests
{
    [Fact]
    public void Returns_the_existing_request_identifier_without_replacing_it()
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = "request-existing-1" };
        var accessor = new ContextAccessorStub { HttpContext = httpContext };
        var correlation = new HttpCorrelationContext(accessor);

        Assert.Equal("request-existing-1", correlation.CorrelationId);
        Assert.Equal("request-existing-1", httpContext.TraceIdentifier);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Generates_one_shared_identifier_when_the_request_identifier_is_missing(string initialIdentifier)
    {
        var httpContext = new DefaultHttpContext { TraceIdentifier = initialIdentifier };
        var accessor = new ContextAccessorStub { HttpContext = httpContext };
        var first = new HttpCorrelationContext(accessor);
        var second = new HttpCorrelationContext(accessor);

        var generated = first.CorrelationId;

        Assert.False(string.IsNullOrWhiteSpace(generated));
        Assert.Equal(generated, httpContext.TraceIdentifier);
        Assert.Equal(generated, first.CorrelationId);
        Assert.Equal(generated, second.CorrelationId);
    }

    [Fact]
    public void Different_requests_do_not_reuse_a_previously_generated_identifier()
    {
        var firstRequest = new DefaultHttpContext { TraceIdentifier = "" };
        var accessor = new ContextAccessorStub { HttpContext = firstRequest };
        var correlation = new HttpCorrelationContext(accessor);
        var firstIdentifier = correlation.CorrelationId;
        var secondRequest = new DefaultHttpContext { TraceIdentifier = "" };
        accessor.HttpContext = secondRequest;

        var secondIdentifier = correlation.CorrelationId;

        Assert.False(string.IsNullOrWhiteSpace(secondIdentifier));
        Assert.NotEqual(firstIdentifier, secondIdentifier);
        Assert.Equal(firstIdentifier, firstRequest.TraceIdentifier);
        Assert.Equal(secondIdentifier, secondRequest.TraceIdentifier);
    }

    [Fact]
    public void Missing_http_request_throws_instead_of_creating_an_unrelated_identifier()
    {
        var correlation = new HttpCorrelationContext(new ContextAccessorStub());

        Assert.Throws<InvalidOperationException>(() => correlation.CorrelationId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Application_context_and_error_response_share_the_identifier_regardless_of_who_reads_first(
        bool applicationReadsFirst)
    {
        using var services = new ServiceCollection().AddOptions().BuildServiceProvider();
        using var body = new MemoryStream();
        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = "",
            RequestServices = services
        };
        httpContext.Response.Body = body;
        var correlation = new HttpCorrelationContext(new ContextAccessorStub { HttpContext = httpContext });
        string? identifierBeforeHandling = applicationReadsFirst ? correlation.CorrelationId : null;

        var handled = await new ApiExceptionHandler().TryHandleAsync(
            httpContext, new ForbiddenException(), CancellationToken.None);

        Assert.True(handled);
        var identifier = correlation.CorrelationId;
        Assert.False(string.IsNullOrWhiteSpace(identifier));
        if (applicationReadsFirst)
        {
            Assert.Equal(identifierBeforeHandling, identifier);
        }

        Assert.Equal(identifier, httpContext.TraceIdentifier);
        Assert.Equal(identifier, httpContext.Response.Headers["X-Correlation-ID"].ToString());
        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body);
        Assert.Equal(identifier, document.RootElement.GetProperty("error").GetProperty("correlationId").GetString());
    }

    private sealed class ContextAccessorStub : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}
