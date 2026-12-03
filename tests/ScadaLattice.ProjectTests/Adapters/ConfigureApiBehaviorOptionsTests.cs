using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ConfigureApiBehaviorOptionsTests
{
    [Fact]
    public void Validation_failure_returns_400_json_with_the_shared_error_envelope()
    {
        using var context = new ValidationContext("validation-request-1");
        context.ModelState.AddModelError("name", "Invalid input.");

        var result = context.CreateResult();

        Assert.Equal(400, result.StatusCode);
        Assert.Contains("application/json", result.ContentTypes);
        var response = Assert.IsType<ApiErrorResponse>(result.Value);
        Assert.Equal("VALIDATION_ERROR", response.Error.Code);
        Assert.False(string.IsNullOrWhiteSpace(response.Error.Message));
        Assert.Equal("validation-request-1", response.Error.CorrelationId);
        Assert.Equal(response.Error.CorrelationId, context.HttpContext.Response.Headers["X-Correlation-ID"].ToString());

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var document = JsonDocument.Parse(json);
        Assert.Single(document.RootElement.EnumerateObject());
        var error = document.RootElement.GetProperty("error");
        Assert.Equal("VALIDATION_ERROR", error.GetProperty("code").GetString());
        Assert.Equal("validation-request-1", error.GetProperty("correlationId").GetString());
        Assert.Equal(JsonValueKind.Array, error.GetProperty("details").GetProperty("name").ValueKind);
    }

    [Fact]
    public void Reports_each_invalid_field_path_and_excludes_fields_without_errors()
    {
        using var context = new ValidationContext("validation-request-1");
        context.ModelState.AddModelError("$.name", "Invalid type.");
        context.ModelState.AddModelError("metadata.title", "Invalid value.");
        context.ModelState.SetModelValue("validField", "valid", "valid");

        var response = Assert.IsType<ApiErrorResponse>(context.CreateResult().Value);

        Assert.NotNull(response.Error.Details);
        Assert.Equal(2, response.Error.Details.Count);
        Assert.False(response.Error.Details.ContainsKey("validField"));
        foreach (var field in new[] { "$.name", "metadata.title" })
        {
            var messages = Assert.IsType<string[]>(response.Error.Details[field]);
            Assert.False(string.IsNullOrWhiteSpace(Assert.Single(messages)));
        }
    }

    [Fact]
    public void Whole_body_failure_uses_the_root_path()
    {
        using var context = new ValidationContext("validation-request-1");
        context.ModelState.AddModelError("", "A request body is required.");

        var response = Assert.IsType<ApiErrorResponse>(context.CreateResult().Value);

        Assert.NotNull(response.Error.Details);
        Assert.Single(response.Error.Details);
        Assert.Single(Assert.IsType<string[]>(response.Error.Details["$"]));
    }

    [Fact]
    public void Does_not_expose_submitted_values_parser_messages_or_internal_exception_details()
    {
        using var context = new ValidationContext("validation-request-1");
        context.ModelState.AddModelError("name", "Submitted password: secret-value");
        context.ModelState.SetModelValue("name", "private-input", "private-input");
        var metadata = new EmptyModelMetadataProvider().GetMetadataForType(typeof(string));
        context.ModelState.AddModelError("body",
            new InvalidOperationException(@"Parser details: C:\private\settings.json"), metadata);

        var response = Assert.IsType<ApiErrorResponse>(context.CreateResult().Value);
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.DoesNotContain("secret-value", json);
        Assert.DoesNotContain("private-input", json);
        Assert.DoesNotContain("Parser details", json);
        Assert.DoesNotContain("settings.json", json);
        Assert.DoesNotContain("InvalidOperationException", json);
        Assert.NotNull(response.Error.Details);
        Assert.True(response.Error.Details.ContainsKey("name"));
        Assert.True(response.Error.Details.ContainsKey("body"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_correlation_identifier_is_generated_and_shared_with_the_response(string initialIdentifier)
    {
        using var context = new ValidationContext(initialIdentifier);
        context.ModelState.AddModelError("name", "Invalid input.");

        var response = Assert.IsType<ApiErrorResponse>(context.CreateResult().Value);

        Assert.False(string.IsNullOrWhiteSpace(response.Error.CorrelationId));
        Assert.Equal(context.HttpContext.TraceIdentifier, response.Error.CorrelationId);
        Assert.Equal(response.Error.CorrelationId, context.HttpContext.Response.Headers["X-Correlation-ID"].ToString());
    }

    [Fact]
    public void Shared_options_resolve_the_correlation_context_from_each_current_request()
    {
        var options = new ApiBehaviorOptions();
        new ConfigureApiBehaviorOptions().Configure(options);
        using var first = new ValidationContext("first-request");
        using var second = new ValidationContext("second-request");
        first.ModelState.AddModelError("name", "Invalid input.");
        second.ModelState.AddModelError("name", "Invalid input.");

        var firstResponse = Assert.IsType<ApiErrorResponse>(first.CreateResult(options).Value);
        var secondResponse = Assert.IsType<ApiErrorResponse>(second.CreateResult(options).Value);

        Assert.Equal("first-request", firstResponse.Error.CorrelationId);
        Assert.Equal("second-request", secondResponse.Error.CorrelationId);
    }

    private sealed class ValidationContext : IDisposable
    {
        private readonly ServiceProvider _services;
        private readonly IServiceScope _scope;

        public DefaultHttpContext HttpContext { get; }
        public ModelStateDictionary ModelState { get; } = new();

        public ValidationContext(string correlationId)
        {
            HttpContext = new DefaultHttpContext { TraceIdentifier = correlationId };
            var services = new ServiceCollection();
            services.AddSingleton<IHttpContextAccessor>(new ContextAccessorStub { HttpContext = HttpContext });
            services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            _services = services.BuildServiceProvider(validateScopes: true);
            _scope = _services.CreateScope();
            HttpContext.RequestServices = _scope.ServiceProvider;
        }

        public BadRequestObjectResult CreateResult(ApiBehaviorOptions? options = null)
        {
            if (options is null)
            {
                options = new ApiBehaviorOptions();
                new ConfigureApiBehaviorOptions().Configure(options);
            }

            var actionContext = new ActionContext(HttpContext, new RouteData(), new ActionDescriptor(), ModelState);
            return Assert.IsType<BadRequestObjectResult>(options.InvalidModelStateResponseFactory(actionContext));
        }

        public void Dispose()
        {
            _scope.Dispose();
            _services.Dispose();
        }
    }

    private sealed class ContextAccessorStub : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}
