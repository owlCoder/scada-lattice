using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Simulators;
using ScadaLattice.Adapters.Simulation;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.LifecycleTests.EndToEnd;

/// <summary>
/// The lifecycle of an instance through the HTTP API of a running application: the real controller, handler,
/// instance store, runtime, worker and telemetry publisher, with the stand-in ports of the Development environment.
/// </summary>
public sealed class LifecycleFlowTests
{
    private const string OperatorId = "operator-1";

    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid ProjectB = Guid.Parse("b0000000-0000-0000-0000-000000000002");

    private static readonly IReadOnlyDictionary<string, double> TankParameters = new Dictionary<string, double>
    {
        ["capacityM3"] = 10,
        ["initialM3"] = 4,
        ["inflowM3PerS"] = 0.1,
        ["outflowM3PerS"] = 0.05
    };

    [Fact]
    public async Task Instance_GoesThroughTheWholeLifecycleOverHttp()
    {
        await using var app = await LifecycleApp.StartAsync();
        var instance = await app.RegisterTankAsync(ProjectA);

        AssertConfirmed(await app.PostAsync(ProjectA, instance.Id, "start", 1), "RUNNING", 2);

        // While running, the worker steps the instance on every tick and publishes each step.
        var running = await app.WaitForStepAsync(
            ProjectA, instance.Id, step => step.SimulatedAt >= TimeSpan.FromSeconds(3));
        Assert.Equal(TimeSpan.FromSeconds(running.Sequence), running.SimulatedAt);

        var paused = await app.PostAsync(ProjectA, instance.Id, "pause", 2);
        AssertConfirmed(paused, "PAUSED", 3);
        var pausedAt = SimulatedAt(paused);

        // Paused: the simulated time stands still and no later step is published.
        await Task.Delay(200);
        await app.AssertStoredAsync(ProjectA, instance.Id, InstanceState.Paused, 3, pausedAt);
        Assert.True(app.LatestStep(ProjectA, instance.Id)!.SimulatedAt <= pausedAt);

        // A client that still holds an old version is refused and the instance stays as it is.
        var stale = await app.PostAsync(ProjectA, instance.Id, "resume", 2);
        var details = AssertRefused(stale, HttpStatusCode.Conflict, "CONFLICT").GetProperty("details");
        Assert.Equal(StateVersionConflictException.ErrorCode, details.GetProperty("domainCode").GetString());
        Assert.Equal(3, details.GetProperty("actualStateVersion").GetInt32());
        await app.AssertStoredAsync(ProjectA, instance.Id, InstanceState.Paused, 3, pausedAt);

        AssertConfirmed(await app.PostAsync(ProjectA, instance.Id, "resume", 3), "RUNNING", 4);
        await app.WaitForStepAsync(
            ProjectA, instance.Id, step => step.SimulatedAt >= pausedAt + TimeSpan.FromSeconds(10));

        AssertConfirmed(await app.PostAsync(ProjectA, instance.Id, "stop", 4), "STOPPED", 5);
        await Task.Delay(100);
        var lastSequenceBeforeReset = app.LatestStep(ProjectA, instance.Id)!.Sequence;

        var reset = await app.PostAsync(ProjectA, instance.Id, "reset", 5);
        AssertConfirmed(reset, "READY", 6);
        Assert.Equal(TimeSpan.Zero, SimulatedAt(reset));

        // After a reset the simulated time starts again from zero, while the sequence keeps growing.
        AssertConfirmed(await app.PostAsync(ProjectA, instance.Id, "start", 6), "RUNNING", 7);
        var afterReset = await app.WaitForStepAsync(
            ProjectA, instance.Id, step => step.Sequence > lastSequenceBeforeReset);
        Assert.True(afterReset.SimulatedAt < TimeSpan.FromSeconds(10));

        Assert.Equal(
            new[]
            {
                (LifecycleAuditActions.Start, LifecycleAuditOutcomes.Succeeded),
                (LifecycleAuditActions.Pause, LifecycleAuditOutcomes.Succeeded),
                (LifecycleAuditActions.Resume, LifecycleAuditOutcomes.Failed),
                (LifecycleAuditActions.Resume, LifecycleAuditOutcomes.Succeeded),
                (LifecycleAuditActions.Stop, LifecycleAuditOutcomes.Succeeded),
                (LifecycleAuditActions.Reset, LifecycleAuditOutcomes.Succeeded),
                (LifecycleAuditActions.Start, LifecycleAuditOutcomes.Succeeded)
            },
            app.Audit.Events.Select(auditEvent => (auditEvent.Action, auditEvent.Outcome)).ToArray());
        Assert.All(app.Audit.Events, auditEvent => Assert.Equal(OperatorId, auditEvent.ActorId));
    }

    [Fact]
    public async Task Requests_ForAnotherProjectOrWithoutACaller_ChangeNothing()
    {
        await using var app = await LifecycleApp.StartAsync();
        var instance = await app.RegisterTankAsync(ProjectA);

        var otherProject = await app.PostAsync(ProjectB, instance.Id, "start", 1);
        Assert.Equal(HttpStatusCode.NotFound, otherProject.Status);

        var anonymous = await app.PostAsync(ProjectA, instance.Id, "start", 1, userId: null);
        AssertRefused(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");

        await Task.Delay(100);
        await app.AssertStoredAsync(ProjectA, instance.Id, InstanceState.Ready, 1, TimeSpan.Zero);
        Assert.Null(app.LatestStep(ProjectA, instance.Id));
    }

    private static void AssertConfirmed(HttpResult response, string state, int stateVersion)
    {
        Assert.Equal(HttpStatusCode.OK, response.Status);
        Assert.Equal(state, response.Body.GetProperty("state").GetString());
        Assert.Equal(stateVersion, response.Body.GetProperty("stateVersion").GetInt32());
    }

    private static JsonElement AssertRefused(HttpResult response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.Status);
        var error = response.Body.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        return error;
    }

    private static TimeSpan SimulatedAt(HttpResult response) =>
        TimeSpan.FromSeconds(response.Body.GetProperty("simulatedAtSeconds").GetDouble());

    private sealed record HttpResult(HttpStatusCode Status, JsonElement Body);

    /// <summary>
    /// The application with the registrations used for the lifecycle, on a free local port. A request carrying
    /// the test user header is treated as signed in by that user.
    /// </summary>
    private sealed class LifecycleApp : IAsyncDisposable
    {
        private const string UserHeader = "X-Test-User";

        private readonly WebApplication _app;
        private readonly HttpClient _client;

        private LifecycleApp(WebApplication app, HttpClient client)
        {
            _app = app;
            _client = client;
        }

        public DevelopmentLifecycleAuditPort Audit =>
            (DevelopmentLifecycleAuditPort)_app.Services.GetRequiredService<ILifecycleAuditPort>();

        private InMemoryTelemetryPublisher Publisher =>
            (InMemoryTelemetryPublisher)_app.Services.GetRequiredService<ITelemetryPublisher>();

        private ISimulatorInstanceRepository Instances =>
            _app.Services.GetRequiredService<ISimulatorInstanceRepository>();

        public static async Task<LifecycleApp> StartAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development,
                ApplicationName = typeof(SimulatorLifecycleController).Assembly.GetName().Name
            });

            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SimulatorLifecycleServiceCollectionExtensions.StepSecondsKey] = "1",
                [SimulatorLifecycleServiceCollectionExtensions.TickIntervalKey] = "20"
            });

            builder.Services.AddControllers().AddApplicationPart(typeof(SimulatorLifecycleController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

            builder.Services.AddInMemorySimulatorRegistry();
            builder.Services.AddSingleton<ISimulatorModelFactory, TankModelFactory>();
            builder.Services.AddSimulatorLifecycle(builder.Configuration, builder.Environment);

            var app = builder.Build();
            app.UseExceptionHandler();
            app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
            app.Use(SignInTestUser);
            app.MapControllers();

            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(timeout.Token);

                var address = app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!
                    .Addresses.Single();

                return new LifecycleApp(app, new HttpClient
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

        public async Task<SimulatorInstance> RegisterTankAsync(Guid projectId)
        {
            var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), projectId, "tank-model", "tank-01", TankParameters);
            await Instances.AddAsync(instance);
            return instance;
        }

        public async Task<HttpResult> PostAsync(
            Guid projectId,
            Guid instanceId,
            string operation,
            int expectedStateVersion,
            string? userId = OperatorId)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"/api/v1/instances/{instanceId:D}/{operation}?projectId={projectId:D}")
            {
                Content = JsonContent.Create(new LifecycleRequest { ExpectedStateVersion = expectedStateVersion })
            };

            if (userId is not null)
            {
                request.Headers.Add(UserHeader, userId);
            }

            using var response = await _client.SendAsync(request);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return new HttpResult(response.StatusCode, json.RootElement.Clone());
        }

        public SimulationStepOutput? LatestStep(Guid projectId, Guid instanceId) =>
            Publisher.GetLatest(projectId, instanceId);

        public async Task<SimulationStepOutput> WaitForStepAsync(
            Guid projectId,
            Guid instanceId,
            Func<SimulationStepOutput, bool> condition)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                var latest = LatestStep(projectId, instanceId);
                if (latest is not null && condition(latest))
                {
                    return latest;
                }

                await Task.Delay(10);
            }

            throw new TimeoutException("The expected simulation step was not published in time.");
        }

        public async Task AssertStoredAsync(
            Guid projectId,
            Guid instanceId,
            InstanceState state,
            int stateVersion,
            TimeSpan simulatedAt)
        {
            var stored = await Instances.GetAsync(projectId, instanceId);

            Assert.NotNull(stored);
            Assert.Equal(state, stored.State);
            Assert.Equal(stateVersion, stored.StateVersion);
            Assert.Equal(simulatedAt, stored.SimulatedAt);
        }

        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        private static Task SignInTestUser(HttpContext context, Func<Task> next)
        {
            var userId = context.Request.Headers[UserHeader].ToString();
            if (!string.IsNullOrWhiteSpace(userId))
            {
                context.User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, userId) }, "test"));
            }

            return next();
        }
    }
}