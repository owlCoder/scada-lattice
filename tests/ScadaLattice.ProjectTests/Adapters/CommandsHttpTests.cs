using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Commands;
using ScadaLattice.Adapters.Rest.Commands.Development;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Commands.Development;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class CommandsHttpTests
{
    private static readonly Guid Project = DevelopmentCommandDemo.ProjectId;
    private static readonly Guid TankA = DevelopmentCommandDemo.TankAId;
    private static readonly Guid TankB = DevelopmentCommandDemo.TankBId;
    private const string OperatorToken = "integration-test-operator";
    private const string ViewerToken = "integration-test-viewer";

    [Fact]
    public async Task Operator_changes_the_live_target_and_can_read_the_same_execution()
    {
        await using var host = await Host.StartAsync();
        var before = await host.ReadTargetAsync(TankA);
        var other = await host.ReadTargetAsync(TankB);
        Assert.Equal("RUNNING", before["state"]!.GetValue<string>());
        Assert.Equal(40d, before["levelPercent"]!.GetValue<double>());
        Assert.False(before["pumpEnabled"]!.GetValue<bool>());
        Assert.Equal("set_pump", before["commands"]![0]!["commandId"]!.GetValue<string>());

        using var response = await host.PumpAsync(TankA, enabled: true);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        var id = body["commandExecutionId"]!.GetValue<string>();
        Assert.Equal("SUCCEEDED", body["outcome"]!.GetValue<string>());
        Assert.Equal(2, body["stateVersion"]!.GetValue<int>());
        Assert.Equal(Correlation(response), body["correlationId"]!.GetValue<string>());
        var after = await host.ReadTargetAsync(TankA);
        Assert.True(after["pumpEnabled"]!.GetValue<bool>());
        Assert.Equal(2, after["stateVersion"]!.GetValue<int>());
        Assert.True(JsonNode.DeepEquals(other, await host.ReadTargetAsync(TankB)));

        using var history = await host.GetAsync(PathFor(TankA) + "?page=1&pageSize=1", ViewerToken);
        Assert.Equal(HttpStatusCode.OK, history.StatusCode);
        var page = await ReadAsync(history);
        Assert.Equal(1, page["totalCount"]!.GetValue<int>());
        Assert.Equal(id, page["items"]![0]!["commandExecutionId"]!.GetValue<string>());
        using var detail = await host.GetAsync(PathFor(TankA) + "/" + id, ViewerToken);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var execution = await ReadAsync(detail);
        Assert.True(execution["args"]!["enabled"]!.GetValue<bool>());
        Assert.Equal(DevelopmentCommandAccess.Operator, execution["actorId"]!.GetValue<string>());
        using var wrongInstance = await host.GetAsync(PathFor(TankB) + "/" + id, ViewerToken);
        await AssertErrorAsync(wrongInstance, HttpStatusCode.NotFound, "NOT_FOUND");
        var audit = Assert.Single(host.Events);
        Assert.Equal(Guid.Parse(id), audit.CommandExecutionId);
        Assert.Equal(Correlation(response), audit.CorrelationId);
        Assert.Equal(CommandAuditOutcomes.Succeeded, audit.Outcome);
    }

    [Fact]
    public async Task Viewer_is_denied_and_audited_without_mutation_AT_SC_04()
    {
        await using var host = await Host.StartAsync();
        var before = await host.ReadTargetAsync(TankA);
        using var denied = await host.PumpAsync(TankA, enabled: true, token: ViewerToken);
        await AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.True(JsonNode.DeepEquals(before, await host.ReadTargetAsync(TankA)));
        Assert.Equal(0, host.Applied);
        var audit = Assert.Single(host.Events);
        Assert.Equal(DevelopmentCommandAccess.Viewer, audit.ActorId);
        Assert.Equal(CommandAuditOutcomes.Denied, audit.Outcome);
        Assert.Equal("FORBIDDEN", audit.Reason);
        Assert.Equal("command.execute", audit.Action);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
        Assert.Equal(Correlation(denied), audit.CorrelationId);
    }

    [Fact]
    public async Task Identical_concurrent_requests_apply_once_and_share_the_execution_AT_SC_06()
    {
        await using var host = await Host.StartAsync();
        var responses = await Task.WhenAll(
            host.PumpAsync(TankA, enabled: true, key: "same-key"),
            host.PumpAsync(TankA, enabled: true, key: "same-key"));
        using var first = responses[0];
        using var second = responses[1];
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var id = (await ReadAsync(first))["commandExecutionId"]!.GetValue<string>();
        Assert.Equal(id, (await ReadAsync(second))["commandExecutionId"]!.GetValue<string>());
        Assert.Equal(1, host.Applied);
        Assert.Equal(2, host.Events.Count);
        Assert.All(host.Events, audit => Assert.Equal(Guid.Parse(id), audit.CommandExecutionId));
        Assert.Contains(host.Events, audit => audit.CorrelationId == Correlation(first));
        Assert.Contains(host.Events, audit => audit.CorrelationId == Correlation(second));

        using var changed = await host.PumpAsync(TankA, enabled: false, key: "same-key");
        await AssertErrorAsync(changed, HttpStatusCode.Conflict, "CONFLICT", "IDEMPOTENCY_CONFLICT");
        Assert.Equal(1, host.Applied);
        Assert.True((await host.ReadTargetAsync(TankA))["pumpEnabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Different_concurrent_commands_at_one_version_produce_one_success_and_one_conflict()
    {
        await using var host = await Host.StartAsync();
        var responses = await Task.WhenAll(
            host.PumpAsync(TankA, enabled: true, key: "first-key"),
            host.PumpAsync(TankA, enabled: false, key: "second-key"));
        using var first = responses[0];
        using var second = responses[1];
        var failed = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
        var error = await AssertErrorAsync(failed, HttpStatusCode.Conflict, "CONFLICT", "STATE_VERSION_CONFLICT");
        Assert.Equal(1, error["details"]!["expectedStateVersion"]!.GetValue<int>());
        Assert.Equal(2, error["details"]!["currentStateVersion"]!.GetValue<int>());
        Assert.Equal(1, host.Applied);
        Assert.Equal(2, (await host.ReadTargetAsync(TankA))["stateVersion"]!.GetValue<int>());
    }

    [Fact]
    public async Task Full_tank_interlock_returns_rule_reason_and_execution_id_without_mutation()
    {
        await using var host = await Host.StartAsync();
        var before = await host.ReadTargetAsync(TankB);
        Assert.Equal(100d, before["levelPercent"]!.GetValue<double>());
        using var refused = await host.PumpAsync(TankB, enabled: true);
        var error = await AssertErrorAsync(refused, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE", "INTERLOCK_ACTIVE");
        Assert.Contains("full", error["message"]!.GetValue<string>());
        Assert.Equal(DevelopmentCommandDemo.FullTankRuleId.ToString(), error["details"]!["ruleId"]!.GetValue<string>());
        Assert.Equal("REJECTED", error["details"]!["outcome"]!.GetValue<string>());
        Assert.True(JsonNode.DeepEquals(before, await host.ReadTargetAsync(TankB)));
        Assert.Equal(0, host.Applied);
        var audit = Assert.Single(host.Events);
        Assert.Equal(CommandAuditOutcomes.Failed, audit.Outcome);
        Assert.Equal("INTERLOCK_ACTIVE", audit.Reason);
        Assert.Equal(audit.CommandExecutionId!.Value.ToString(), error["details"]!["commandExecutionId"]!.GetValue<string>());
        Assert.Equal(Correlation(refused), audit.CorrelationId);
    }

    [Fact]
    public async Task Invalid_arguments_keys_and_ranges_are_rejected_by_HTTP_without_model_calls()
    {
        await using var host = await Host.StartAsync();
        var before = await host.ReadTargetAsync(TankA);
        using var wrongType = await host.PostAsync(TankA, "set_pump", new { enabled = "true" }, 1, "wrong-type");
        var type = await AssertErrorAsync(wrongType, HttpStatusCode.BadRequest, "VALIDATION_ERROR", "COMMAND_ARGS_INVALID");
        Assert.Equal("args.enabled", type["details"]!["field"]!.GetValue<string>());

        using var badKey = await host.PumpAsync(TankA, enabled: true, key: "invalid key");
        var key = await AssertErrorAsync(badKey, HttpStatusCode.BadRequest, "VALIDATION_ERROR", "IDEMPOTENCY_KEY_INVALID");
        Assert.Equal("idempotencyKey", key["details"]!["field"]!.GetValue<string>());

        var rangeInstance = await host.AddInstanceAsync(RangeFactory.Id);
        using var outOfRange = await host.PostAsync(rangeInstance, "set_flow", new { rate = 11 }, 1, "outside");
        var range = await AssertErrorAsync(outOfRange, HttpStatusCode.BadRequest, "VALIDATION_ERROR", "COMMAND_ARG_OUT_OF_RANGE");
        Assert.Equal("args.rate", range["details"]!["field"]!.GetValue<string>());
        Assert.Equal(10d, range["details"]!["maximum"]!.GetValue<double>());
        Assert.True(JsonNode.DeepEquals(before, await host.ReadTargetAsync(TankA)));
        Assert.Equal(0, host.Applied);
    }

    [Fact]
    public async Task Unauthenticated_and_cross_project_requests_cannot_access_simulator_state()
    {
        await using var host = await Host.StartAsync();
        using var anonymous = await host.PumpAsync(TankA, enabled: true, token: null);
        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        using var wrongProject = await host.GetAsync($"/api/v1/projects/{Guid.NewGuid()}/command-targets", ViewerToken);
        await AssertErrorAsync(wrongProject, HttpStatusCode.NotFound, "NOT_FOUND");
        using var unknown = await host.PumpAsync(Guid.NewGuid(), enabled: true);
        await AssertErrorAsync(unknown, HttpStatusCode.NotFound, "NOT_FOUND");
        using var malformed = await host.SendAsync(HttpMethod.Post, PathFor(TankA), OperatorToken,
            new StringContent("{", Encoding.UTF8, "application/json"));
        await AssertErrorAsync(malformed, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Equal(0, host.Applied);
    }

    [Fact]
    public async Task Disabled_demo_does_not_mount_command_routes()
    {
        await using var host = await Host.StartAsync(enabled: false);
        using var response = await host.GetAsync($"/api/v1/projects/{Project}/command-targets", OperatorToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_registered_instance_with_an_unavailable_model_returns_503()
    {
        await using var host = await Host.StartAsync();
        var id = await host.AddInstanceAsync("missing-demo-factory");
        using var unavailable = await host.PumpAsync(id, enabled: true);
        await AssertErrorAsync(unavailable, HttpStatusCode.ServiceUnavailable, "DEPENDENCY_UNAVAILABLE");
        Assert.Equal(0, host.Applied);
        Assert.Equal("DEPENDENCY_UNAVAILABLE", Assert.Single(host.Events).Reason);
    }

    private static string PathFor(Guid id) => $"/api/v1/projects/{Project}/instances/{id}/commands";
    private static string Correlation(HttpResponseMessage response) => Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static async Task<JsonNode> AssertErrorAsync(
        HttpResponseMessage response, HttpStatusCode status, string code, string? domainCode = null)
    {
        Assert.Equal(status, response.StatusCode);
        var error = (await ReadAsync(response))["error"]!;
        Assert.Equal(code, error["code"]!.GetValue<string>());
        Assert.Equal(Correlation(response), error["correlationId"]!.GetValue<string>());
        if (domainCode is not null)
        {
            Assert.Equal(domainCode, error["details"]!["domainCode"]!.GetValue<string>());
        }
        return error;
    }

    private sealed class Host(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public IReadOnlyList<CommandAuditEvent> Events => app.Services.GetRequiredService<DevelopmentCommandAudit>().ReadEvents();
        public int Applied => app.Services.GetRequiredService<CountingGateway>().Applied;

        public static async Task<Host> StartAsync(bool enabled = true)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(CommandsController).Assembly.GetName().Name,
                EnvironmentName = "Development"
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Commands:OperatorToken"] = OperatorToken,
                ["Commands:ViewerToken"] = ViewerToken
            });
            var services = builder.Services;
            services.AddHttpContextAccessor();
            services.AddScoped<ICurrentUser, HttpCurrentUser>();
            services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            services.AddSingleton(TimeProvider.System);
            services.AddExceptionHandler<ApiExceptionHandler>();
            services.AddProblemDetails();
            var mvc = services.AddControllers().AddApplicationPart(typeof(CommandsController).Assembly);
            services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            if (enabled)
            {
                mvc.AddDevelopmentCommands(builder.Environment, builder.Configuration.GetSection("Commands"));
                services.AddSingleton<ISimulatorModelFactory, RangeFactory>();
                services.AddSingleton<CountingGateway>();
                services.AddSingleton<IInstanceCommandGateway>(provider => provider.GetRequiredService<CountingGateway>());
            }
            else
            {
                mvc.DisableCommandApi();
            }

            var app = builder.Build();
            try
            {
                app.UseExceptionHandler();
                app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
                app.UseRouting();
                if (enabled)
                {
                    await app.Services.SeedDevelopmentCommandsAsync();
                    app.UseDevelopmentCommandIdentity();
                }
                app.MapControllers();
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(deadline.Token);
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new Host(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public async Task<Guid> AddInstanceAsync(string definitionId)
        {
            var id = Guid.NewGuid();
            var instance = SimulatorInstance.CreateReady(id, Project, definitionId, "Command Test Instance",
                new Dictionary<string, double>());
            await app.Services.GetRequiredService<ISimulatorInstanceRepository>().AddAsync(instance);
            return id;
        }

        public async Task<JsonNode> ReadTargetAsync(Guid instanceId)
        {
            using var response = await GetAsync($"/api/v1/projects/{Project}/command-targets", ViewerToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var targets = (await ReadAsync(response)).AsArray();
            return Assert.Single(targets, item => item!["instanceId"]!.GetValue<string>() == instanceId.ToString())!;
        }

        public Task<HttpResponseMessage> PumpAsync(
            Guid instanceId, bool enabled, int version = 1, string key = "pump-command", string? token = OperatorToken) =>
            PostAsync(instanceId, "set_pump", new { enabled }, version, key, token);

        public Task<HttpResponseMessage> GetAsync(string path, string? token) => SendAsync(HttpMethod.Get, path, token);

        public Task<HttpResponseMessage> PostAsync(
            Guid instanceId, string commandId, object args, int version, string key, string? token = OperatorToken) =>
            SendAsync(HttpMethod.Post, PathFor(instanceId), token,
                JsonContent.Create(new { commandId, args, expectedStateVersion = version, idempotencyKey = key }));

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token, HttpContent? content = null)
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            if (token is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
            return await client.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class RangeFactory : ISimulatorModelFactory
    {
        public const string Id = "sc06-http-range-fixture";

        public SimulatorManifest Manifest { get; } = new("1.0", Id, "Range Test",
            new Dictionary<string, double>(), [],
            [new CommandDescriptor("set_flow", new Dictionary<string, SimulatorValueType> { ["rate"] = SimulatorValueType.Integer },
                new Dictionary<string, CommandArgRange> { ["rate"] = new(0, 10) })]);

        public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters) =>
            throw new InvalidOperationException("Out-of-range input must be rejected before the simulator is used.");
    }

    private sealed class CountingGateway(DevelopmentCommandRuntime runtime) : IInstanceCommandGateway
    {
        private int _applied;
        public int Applied => Volatile.Read(ref _applied);

        public Task<InstanceRuntimeState> GetStateAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken) =>
            runtime.GetStateAsync(projectId, instanceId, cancellationToken);

        public async Task<InstanceCommandOutcome> ExecuteAsync(
            Guid projectId, Guid instanceId, string commandId, IReadOnlyDictionary<string, SimulatorValue> args,
            int expectedStateVersion, CancellationToken cancellationToken)
        {
            var result = await runtime.ExecuteAsync(projectId, instanceId, commandId, args, expectedStateVersion, cancellationToken);
            if (result.Kind == InstanceCommandOutcomeKind.Applied)
            {
                Interlocked.Increment(ref _applied);
            }
            return result;
        }
    }
}
