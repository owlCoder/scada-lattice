using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Simulators;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Adapters;

public sealed class LifecycleHttpTests
{
    [Theory]
    [InlineData("start", LifecycleOperation.Start, InstanceState.Running)]
    [InlineData("pause", LifecycleOperation.Pause, InstanceState.Paused)]
    [InlineData("resume", LifecycleOperation.Resume, InstanceState.Running)]
    [InlineData("stop", LifecycleOperation.Stop, InstanceState.Stopped)]
    [InlineData("reset", LifecycleOperation.Reset, InstanceState.Ready)]
    public async Task LifecycleEndpoint_ReturnsConfirmedResult(
        string endpoint,
        LifecycleOperation operation,
        InstanceState state)
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var simulatedAt = operation == LifecycleOperation.Reset
            ? TimeSpan.Zero
            : TimeSpan.FromSeconds(15);

        var handler = new TestLifecycleHandler
        {
            Result = new LifecycleResult(
                instanceId, state, 4, simulatedAt)
        };

        await using var host = await TestHost.StartAsync(handler);

        using var response = await host.Client.PostAsJsonAsync(
            CreateUrl(instanceId, projectId, endpoint),
            new LifecycleRequest { ExpectedStateVersion = 3 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            "application/json",
            response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var result = json.RootElement;

        Assert.Equal(
            instanceId, result.GetProperty("instanceId").GetGuid());

        Assert.Equal(
            state.ToString().ToUpperInvariant(),
            result.GetProperty("state").GetString());

        Assert.Equal(
            4, result.GetProperty("stateVersion").GetInt32());

        Assert.Equal(
            simulatedAt.TotalSeconds,
            result.GetProperty("simulatedAtSeconds").GetDouble());

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(operation, handler.Operation);
        Assert.Equal(
            new LifecycleCommand(projectId, instanceId, 3),
            handler.Command);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"expectedStateVersion\":0}")]
    [InlineData("{\"expectedStateVersion\":-1}")]
    [InlineData("{\"expectedStateVersion\":\"abc\"}")]
    [InlineData("{")]
    public async Task InvalidRequest_ReturnsBadRequest(string json)
    {
        var handler = new TestLifecycleHandler();

        await using var host = await TestHost.StartAsync(handler);

        using var content = new StringContent(
            json, Encoding.UTF8, "application/json");

        using var response = await host.Client.PostAsync(
            CreateUrl(Guid.NewGuid(), Guid.NewGuid(), "start"),
            content);

        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmptyIdentifier_ReturnsBadRequest(
        bool emptyProjectId)
    {
        var handler = new TestLifecycleHandler();

        await using var host = await TestHost.StartAsync(handler);

        var projectId = emptyProjectId
            ? Guid.Empty
            : Guid.NewGuid();

        var instanceId = emptyProjectId
            ? Guid.NewGuid()
            : Guid.Empty;

        using var response = await host.Client.PostAsJsonAsync(
            CreateUrl(instanceId, projectId, "start"),
            new LifecycleRequest { ExpectedStateVersion = 1 });

        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        Assert.Equal(0, handler.CallCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?projectId=not-a-guid")]
    public async Task MissingOrInvalidProjectId_ReturnsBadRequest(
        string query)
    {
        var handler = new TestLifecycleHandler();

        await using var host = await TestHost.StartAsync(handler);

        using var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/instances/{Guid.NewGuid():D}/start{query}",
            new LifecycleRequest { ExpectedStateVersion = 1 });

        await AssertErrorAsync(
            response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task StateVersionConflict_ReturnsConflict()
    {
        var handler = new TestLifecycleHandler
        {
            Failure = new StateVersionConflictException(2, 3)
        };

        await using var host = await TestHost.StartAsync(handler);

        using var response = await host.Client.PostAsJsonAsync(
            CreateUrl(Guid.NewGuid(), Guid.NewGuid(), "pause"),
            new LifecycleRequest { ExpectedStateVersion = 2 });

        var error = await AssertErrorAsync(
            response, HttpStatusCode.Conflict, "CONFLICT");

        var details = error.GetProperty("details");

        Assert.Equal(
            "STATE_VERSION_CONFLICT",
            details.GetProperty("domainCode").GetString());

        Assert.Equal(
            2, details.GetProperty("expectedStateVersion").GetInt32());

        Assert.Equal(
            3, details.GetProperty("actualStateVersion").GetInt32());

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task InvalidTransition_ReturnsConflict()
    {
        var handler = new TestLifecycleHandler
        {
            Failure = new InvalidStateTransitionException(
                InstanceState.Running, "Start")
        };

        await using var host = await TestHost.StartAsync(handler);

        using var response = await host.Client.PostAsJsonAsync(
            CreateUrl(Guid.NewGuid(), Guid.NewGuid(), "start"),
            new LifecycleRequest { ExpectedStateVersion = 2 });

        var error = await AssertErrorAsync(
            response, HttpStatusCode.Conflict, "CONFLICT");

        var details = error.GetProperty("details");

        Assert.Equal(
            "STATE_CONFLICT",
            details.GetProperty("domainCode").GetString());

        Assert.Equal(
            "RUNNING",
            details.GetProperty("state").GetString());

        Assert.Equal(
            "Start",
            details.GetProperty("operation").GetString());

        Assert.Equal(1, handler.CallCount);
    }

    [Theory]
    [InlineData(401, "UNAUTHENTICATED")]
    [InlineData(403, "FORBIDDEN")]
    [InlineData(404, "NOT_FOUND")]
    [InlineData(503, "DEPENDENCY_UNAVAILABLE")]
    [InlineData(500, "INTERNAL_ERROR")]
    public async Task ApplicationFailure_ReturnsSharedErrorContract(
        int status,
        string code)
    {
        Exception failure = status switch
        {
            401 => new UnauthenticatedException(),
            403 => new ForbiddenException(),
            404 => new SimulatorInstanceNotFoundException(Guid.NewGuid()),
            503 => new DependencyUnavailableException(),
            500 => new InvalidOperationException("Internal test details."),
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };

        var handler = new TestLifecycleHandler
        {
            Failure = failure
        };

        await using var host = await TestHost.StartAsync(handler);

        using var response = await host.Client.PostAsJsonAsync(
            CreateUrl(Guid.NewGuid(), Guid.NewGuid(), "start"),
            new LifecycleRequest { ExpectedStateVersion = 1 });

        await AssertErrorAsync(
            response, (HttpStatusCode)status, code);

        Assert.Equal(1, handler.CallCount);

        if (status == 500)
        {
            Assert.DoesNotContain(
                "Internal test details.",
                await response.Content.ReadAsStringAsync());
        }
    }

    [Theory]
    [InlineData("POST", "not-a-guid", "application/json", 404, "NOT_FOUND")]
    [InlineData("POST", "valid", "text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    [InlineData("GET", "valid", null, 405, "METHOD_NOT_ALLOWED")]
    public async Task FrameworkErrors_ReturnSharedErrorContract(
        string method,
        string instance,
        string? contentType,
        int status,
        string code)
    {
        var handler = new TestLifecycleHandler();

        await using var host = await TestHost.StartAsync(handler);

        var id = instance == "valid"
            ? Guid.NewGuid().ToString("D")
            : instance;

        using var request = new HttpRequestMessage(
            new HttpMethod(method),
            $"/api/v1/instances/{id}/start?projectId={Guid.NewGuid():D}");

        if (contentType is not null)
        {
            request.Content = new StringContent(
                "{\"expectedStateVersion\":1}",
                Encoding.UTF8,
                contentType);
        }

        using var response = await host.Client.SendAsync(request);

        await AssertErrorAsync(
            response, (HttpStatusCode)status, code);

        Assert.Equal(0, handler.CallCount);
    }

    private static string CreateUrl(
        Guid instanceId,
        Guid projectId,
        string endpoint) =>
        $"/api/v1/instances/{instanceId:D}/{endpoint}?projectId={projectId:D}";

    private static async Task<JsonElement> AssertErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code)
    {
        Assert.Equal(status, response.StatusCode);

        Assert.Equal(
            "application/json",
            response.Content.Headers.ContentType?.MediaType);

        using var json = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync());

        var error = json.RootElement.GetProperty("error");

        Assert.Equal(code, error.GetProperty("code").GetString());

        var correlationId = Assert.Single(
            response.Headers.GetValues("X-Correlation-ID"));

        Assert.False(string.IsNullOrWhiteSpace(correlationId));

        Assert.Equal(
            correlationId,
            error.GetProperty("correlationId").GetString());

        return error.Clone();
    }

    private sealed class TestLifecycleHandler : ILifecycleHandler
    {
        public LifecycleResult? Result { get; init; }

        public Exception? Failure { get; init; }

        public int CallCount { get; private set; }

        public LifecycleCommand? Command { get; private set; }

        public LifecycleOperation? Operation { get; private set; }

        public Task<LifecycleResult> HandleAsync(
            LifecycleCommand command,
            LifecycleOperation operation,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            CallCount++;
            Command = command;
            Operation = operation;

            if (Failure is not null)
            {
                throw Failure;
            }

            return Task.FromResult(
                Result ?? throw new InvalidOperationException(
                    "No test result was configured."));
        }
    }

    private sealed class TestHost(
        WebApplication app,
        HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client => client;

        public static async Task<TestHost> StartAsync(
            TestLifecycleHandler handler)
        {
            var builder = WebApplication.CreateBuilder(
                new WebApplicationOptions
                {
                    EnvironmentName = "Development",
                    ApplicationName = typeof(SimulatorLifecycleController)
                        .Assembly.GetName().Name
                });

            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();

            builder.Services.AddControllers()
                .AddApplicationPart(
                    typeof(SimulatorLifecycleController).Assembly);

            builder.Services
                .ConfigureOptions<ConfigureApiBehaviorOptions>();

            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();

            builder.Services.AddScoped<
                ICorrelationContext, HttpCorrelationContext>();

            builder.Services.AddSingleton<ILifecycleHandler>(handler);

            var app = builder.Build();

            app.UseExceptionHandler();
            app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
            app.MapControllers();

            try
            {
                using var timeout = new CancellationTokenSource(
                    TimeSpan.FromSeconds(15));

                await app.StartAsync(timeout.Token);

                var address = app.Services
                    .GetRequiredService<IServer>()
                    .Features
                    .Get<IServerAddressesFeature>()!
                    .Addresses.Single();

                return new TestHost(
                    app,
                    new HttpClient
                    {
                        BaseAddress = new Uri(address),
                        Timeout = TimeSpan.FromSeconds(10)
                    });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }
}
