using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Simulators;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry;

namespace ScadaLattice.SimulatorTests.Http;

/// <summary>
/// The simulator operations through real HTTP: routing, JSON, the shared error contract and the same service
/// registration the application uses.
/// </summary>
public sealed class SimulatorsHttpTests
{
    private const string Alice = "alice";
    private const string Instances = "/api/v1/simulators/instances";

    [Fact]
    public async Task Definitions_ListEverySimulator_WithItsManifest()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Get, "/api/v1/simulators/definitions", Alice);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadAsync(response);
        var definitions = json.RootElement.GetProperty("definitions");
        Assert.Equal(
            new[] { "conveyor-model", "tank-model" },
            definitions.EnumerateArray().Select(definition => definition.GetProperty("definitionId").GetString()));
        var tank = definitions[1];
        Assert.Equal("tank-model", tank.GetProperty("definitionId").GetString());
        Assert.Equal("1.0", tank.GetProperty("schemaVersion").GetString());
        Assert.Equal(10, tank.GetProperty("parameters").GetProperty("capacityM3").GetDouble());
        var level = tank.GetProperty("tags")[0];
        Assert.Equal("level", level.GetProperty("id").GetString());
        Assert.Equal("float", level.GetProperty("type").GetString());
        Assert.Equal("read", level.GetProperty("access").GetString());
        Assert.Equal("boolean", tank.GetProperty("commands")[0].GetProperty("args").GetProperty("enabled").GetString());
    }

    [Fact]
    public async Task Register_ReturnsReadyInstance_AndStoresItWithItsTags()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadAsync(response);
        var instanceId = json.RootElement.GetProperty("instanceId").GetGuid();
        Assert.Equal("READY", json.RootElement.GetProperty("state").GetString());
        Assert.Equal(1, json.RootElement.GetProperty("stateVersion").GetInt32());
        Assert.Equal(ProjectConfigVersions.Initial + 1, json.RootElement.GetProperty("projectConfigVersion").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("tags").GetArrayLength());

        using var list = await host.SendAsync(HttpMethod.Get, $"{Instances}?projectId={projectId:D}", Alice);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadAsync(list);
        var listed = listJson.RootElement.GetProperty("instances");
        Assert.Equal(1, listed.GetArrayLength());
        Assert.Equal(instanceId, listed[0].GetProperty("instanceId").GetGuid());
        Assert.Equal("tank-01", listed[0].GetProperty("name").GetString());
        Assert.Equal("tank-model", listed[0].GetProperty("definitionId").GetString());
        Assert.Equal(4, listed[0].GetProperty("parameters").GetProperty("initialM3").GetDouble());

        Assert.Equal(2, (await host.Tags.ListAsync(projectId, instanceId)).Count);
    }

    [Fact]
    public async Task Request_WithoutIdentity_Is401_AndStoresNothing()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var register = await host.SendAsync(HttpMethod.Post, Instances, user: null, Body(projectId, "tank-01"));
        using var definitions = await host.SendAsync(HttpMethod.Get, "/api/v1/simulators/definitions", user: null);

        await AssertErrorAsync(register, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await AssertErrorAsync(definitions, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Empty(await host.Instances.ListAsync(projectId));
    }

    [Fact]
    public async Task ProjectOfAnotherUser_IsReportedAsMissing_AndStoresNothing()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Privatan projekat");

        using var register = await host.SendAsync(HttpMethod.Post, Instances, "bob", Body(projectId, "tank-01"));
        using var list = await host.SendAsync(HttpMethod.Get, $"{Instances}?projectId={projectId:D}", "bob");
        using var missing = await host.SendAsync(HttpMethod.Get, $"{Instances}?projectId={Guid.NewGuid():D}", "bob");

        await AssertErrorAsync(register, HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(list, HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Empty(await host.Instances.ListAsync(projectId));
        Assert.Equal(ProjectConfigVersions.Initial, await host.ConfigVersionAsync(projectId));
    }

    [Fact]
    public async Task ParameterRejectedByTheModel_Is400WithTheFieldName()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.SendAsync(
            HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01", capacityM3: 10, initialM3: 11));

        using var json = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var details = json.RootElement.GetProperty("error").GetProperty("details");
        Assert.Equal("INSTANCE_INVALID", details.GetProperty("domainCode").GetString());
        Assert.Equal("parameters.initialM3", details.GetProperty("field").GetString());
        Assert.Empty(await host.Instances.ListAsync(projectId));
    }

    [Fact]
    public async Task ParameterOfTheWrongJsonType_Is400()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        var body = Body(projectId, "tank-01").Replace("\"capacityM3\":10", "\"capacityM3\":\"ten\"");

        using var response = await host.SendAsync(HttpMethod.Post, Instances, Alice, body);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Empty(await host.Instances.ListAsync(projectId));
    }

    [Fact]
    public async Task DuplicateName_Is409()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        using var first = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        using var second = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        using var json = await AssertErrorAsync(second, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal("DUPLICATE_INSTANCE_NAME", DomainCode(json));
        Assert.Single(await host.Instances.ListAsync(projectId));
    }

    [Fact]
    public async Task UnknownDefinition_Is422()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.SendAsync(
            HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01", definitionId: "boiler-model"));

        using var json = await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE");
        Assert.Equal("UNKNOWN_SIMULATOR_DEFINITION", DomainCode(json));
    }

    [Fact]
    public async Task UnsupportedSchemaVersion_Is422WithTheSupportedVersion()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.SendAsync(
            HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01", schemaVersion: "2.0"));

        using var json = await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE");
        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", DomainCode(json));
        var supported = json.RootElement.GetProperty("error").GetProperty("details").GetProperty("supportedVersions");
        Assert.Equal("1.0", supported[0].GetString());
    }

    [Fact]
    public async Task Remove_DeletesTheInstanceAndItsTags()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        using var registered = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));
        using var registeredJson = await ReadAsync(registered);
        var instanceId = registeredJson.RootElement.GetProperty("instanceId").GetGuid();

        using var response = await host.SendAsync(
            HttpMethod.Delete, $"{Instances}/{instanceId:D}?projectId={projectId:D}", Alice);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadAsync(response);
        Assert.Equal(instanceId, json.RootElement.GetProperty("instanceId").GetGuid());
        Assert.Equal(2, json.RootElement.GetProperty("removedTagCount").GetInt32());
        Assert.Equal(ProjectConfigVersions.Initial + 2, json.RootElement.GetProperty("projectConfigVersion").GetInt32());
        Assert.Empty(await host.Instances.ListAsync(projectId));
        Assert.Empty(await host.Tags.ListAsync(projectId));
    }

    [Fact]
    public async Task Remove_UnknownInstance_Is404()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.SendAsync(
            HttpMethod.Delete, $"{Instances}/{Guid.NewGuid():D}?projectId={projectId:D}", Alice);

        using var json = await AssertErrorAsync(response, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal("INSTANCE_NOT_FOUND", DomainCode(json));
    }

    [Fact]
    public async Task RegisterAndRemove_AreAudited_WithTheProjectAndTheInstance()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        using var created = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));
        using var createdJson = await ReadAsync(created);
        var instanceId = createdJson.RootElement.GetProperty("instanceId").GetGuid();

        using var removed = await host.SendAsync(HttpMethod.Delete, $"{Instances}/{instanceId:D}?projectId={projectId:D}", Alice);

        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var events = host.Audit(projectId);
        Assert.Equal(
            new[] { SimulatorAuditActions.Register, SimulatorAuditActions.Remove },
            events.Select(auditEvent => auditEvent.Action));
        Assert.All(events, auditEvent =>
        {
            Assert.Equal(SimulatorAuditOutcomes.Succeeded, auditEvent.Outcome);
            Assert.Equal(Alice, auditEvent.ActorId);
            Assert.Equal(projectId, auditEvent.ProjectId);
            Assert.Equal(instanceId, auditEvent.InstanceId);
            Assert.Equal(instanceId.ToString("D"), auditEvent.ResourceId);
            Assert.Null(auditEvent.Reason);
            Assert.False(string.IsNullOrWhiteSpace(auditEvent.CorrelationId));
        });
    }

    [Fact]
    public async Task RejectedAndAnonymousRequests_AreAudited_WithTheErrorCodeAsReason()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        using var first = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        using var duplicate = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));
        using var anonymous = await host.SendAsync(HttpMethod.Post, Instances, user: null, Body(projectId, "tank-02"));

        using var duplicateJson = await AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");
        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        var events = host.Audit(projectId);
        Assert.Equal(
            new[] { SimulatorAuditOutcomes.Succeeded, SimulatorAuditOutcomes.Failed, SimulatorAuditOutcomes.Denied },
            events.Select(auditEvent => auditEvent.Outcome));
        Assert.Equal(DomainCode(duplicateJson), events[1].Reason);
        Assert.Equal(Alice, events[1].ActorId);
        Assert.Null(events[1].InstanceId);
        Assert.Equal("UNAUTHENTICATED", events[2].Reason);
        Assert.Null(events[2].ActorId);
        Assert.Single(await host.Instances.ListAsync(projectId));
    }

    [Fact]
    public async Task EventsOfOneRequest_CarryTheCorrelationIdOfItsResponse()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        using var first = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        using var duplicate = await host.SendAsync(HttpMethod.Post, Instances, Alice, Body(projectId, "tank-01"));

        using var json = await AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");
        var correlationId = json.RootElement.GetProperty("error").GetProperty("correlationId").GetString();
        Assert.Equal(correlationId, host.Audit(projectId)[1].CorrelationId);
    }

    private static string Body(
        Guid projectId,
        string name,
        string definitionId = "tank-model",
        string schemaVersion = "1.0",
        double capacityM3 = 10,
        double initialM3 = 4) =>
        JsonSerializer.Serialize(new
        {
            projectId,
            definitionId,
            name,
            parameters = new Dictionary<string, double>
            {
                ["capacityM3"] = capacityM3,
                ["initialM3"] = initialM3,
                ["inflowM3PerS"] = 0.1,
                ["outflowM3PerS"] = 0.05
            },
            schemaVersion
        });

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<JsonDocument> AssertErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string code)
    {
        Assert.Equal(status, response.StatusCode);
        var json = await ReadAsync(response);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("correlationId").GetString()));
        return json;
    }

    private static string? DomainCode(JsonDocument json) =>
        json.RootElement.GetProperty("error").GetProperty("details").GetProperty("domainCode").GetString();

    /// <summary>A user sees only the projects they own. Stands in for SC-12 in these tests.</summary>
    private sealed class OwnerOnlyAuthorization(IProjectRepository projects) : IProjectAuthorizationPort
    {
        public async Task<bool> IsAllowedAsync(
            string userId,
            ProjectAction action,
            Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            if (projectId is null)
            {
                return true;
            }

            var project = await projects.GetAsync(projectId.Value, cancellationToken);
            return project is not null && project.Ownership.UserId == userId;
        }
    }

    private sealed class TestHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public ISimulatorInstanceRepository Instances => app.Services.GetRequiredService<ISimulatorInstanceRepository>();

        public ITagLookup Tags => app.Services.GetRequiredService<ITagLookup>();

        // AddInMemorySimulatorRegistry registers the in-memory audit port, the same one the application uses
        // until the SC-09 adapter is registered.
        public IReadOnlyList<SimulatorAuditEvent> Audit(Guid projectId) =>
            ((DevelopmentSimulatorAudit)app.Services.GetRequiredService<ISimulatorAuditPort>())
            .ReadEvents()
            .Where(auditEvent => auditEvent.ProjectId == projectId)
            .ToArray();

        private IProjectRepository Projects => app.Services.GetRequiredService<IProjectRepository>();

        public static async Task<TestHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(SimulatorsController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(SimulatorsController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddSingleton<IProjectAuthorizationPort, OwnerOnlyAuthorization>();

            // The same three lines as in Program.cs.
            builder.Services.AddInMemoryProjectRepository();
            builder.Services.AddInMemoryTagRegistry();
            builder.Services.AddInMemorySimulatorRegistry();
            builder.Services.AddSimulatorApi();

            var app = builder.Build();
            app.UseExceptionHandler();
            app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
            app.Use(async (context, next) =>
            {
                // Only this test host accepts a test identity header; production code does not.
                var user = context.Request.Headers["X-Test-User"].ToString();
                if (!string.IsNullOrWhiteSpace(user))
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(
                        new[] { new Claim(ClaimTypes.NameIdentifier, user) }, "test"));
                }

                await next(context);
            });
            app.MapControllers();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(timeout.Token);
                var address = app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new TestHost(
                    app,
                    new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public async Task<Guid> AddProjectAsync(string owner, string name)
        {
            var id = Guid.NewGuid();
            var createdAt = new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
            var project = ScadaProject.Create(id, name, owner, owner, createdAt, ProjectConfigChangeReason.Created);
            await Projects.SaveAsync(project, ProjectConfigVersions.NotStored);
            return id;
        }

        public async Task<int> ConfigVersionAsync(Guid projectId) =>
            (await Projects.GetAsync(projectId))!.ConfigVersion;

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? user, string? body = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (user is not null)
            {
                request.Headers.Add("X-Test-User", user);
            }

            if (body is not null)
            {
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            }

            return await client.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }
}