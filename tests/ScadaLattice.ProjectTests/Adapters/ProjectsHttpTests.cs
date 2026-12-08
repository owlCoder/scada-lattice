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
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.ProjectTests.Support;
using ScadaLattice.Application.AccessControl;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ProjectsHttpTests
{
    [Fact]
    public async Task Create_read_list_replay_and_conflict_work_through_http()
    {
        await using var host = await TestHost.StartAsync();
        using var created = await host.CreateAsync("alice", "Postrojenje A", "request-1");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var createdJson = await ReadAsync(created);
        var id = createdJson.RootElement.GetProperty("projectId").GetGuid();
        Assert.Equal(1, createdJson.RootElement.GetProperty("configVersion").GetInt32());
        Assert.Equal("CREATED", createdJson.RootElement.GetProperty("status").GetString());
        Assert.Equal($"/api/v1/projects/{id:D}", created.Headers.Location?.OriginalString);

        using var details = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{id:D}", "alice");
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var detailsJson = await ReadAsync(details);
        Assert.Equal("Postrojenje A", detailsJson.RootElement.GetProperty("name").GetString());
        Assert.Equal("alice", detailsJson.RootElement.GetProperty("ownerId").GetString());
        Assert.Equal("CREATED", detailsJson.RootElement.GetProperty("versions")[0].GetProperty("reason").GetString());

        using var replay = await host.CreateAsync("alice", "  Postrojenje A  ", "request-1");
        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        using var replayJson = await ReadAsync(replay);
        Assert.Equal(id, replayJson.RootElement.GetProperty("projectId").GetGuid());
        Assert.Equal(created.Headers.Location, replay.Headers.Location);

        using var conflict = await host.CreateAsync("alice", "Postrojenje B", "request-1");
        await AssertErrorAsync(conflict, HttpStatusCode.Conflict, "CONFLICT");
        using var conflictJson = await ReadAsync(conflict);
        Assert.Equal("IDEMPOTENCY_CONFLICT", conflictJson.RootElement.GetProperty("error")
            .GetProperty("details").GetProperty("reasonCode").GetString());

        using var list = await host.SendAsync(HttpMethod.Get, "/api/v1/projects", "alice");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadAsync(list);
        var projects = listJson.RootElement.GetProperty("projects");
        Assert.Equal(1, projects.GetArrayLength());
        Assert.Equal(id, projects[0].GetProperty("projectId").GetGuid());
        Assert.Single(await host.Repository.ListAsync());
        Assert.Contains(host.Audit.Events, entry => entry.Reason == "IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task Different_users_have_separate_keys_and_cannot_read_each_others_projects()
    {
        await using var host = await TestHost.StartAsync();
        using var alice = await host.CreateAsync("alice", "Privatan projekat", "shared-key");
        using var aliceJson = await ReadAsync(alice);
        var privateId = aliceJson.RootElement.GetProperty("projectId").GetGuid();
        using var bob = await host.CreateAsync("bob", "Bobov projekat", "shared-key");
        Assert.Equal(HttpStatusCode.Created, bob.StatusCode);

        using var hidden = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{privateId:D}", "bob");
        using var missing = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{Guid.NewGuid():D}", "bob");
        await AssertErrorAsync(hidden, HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
        using var hiddenJson = await ReadAsync(hidden);
        using var missingJson = await ReadAsync(missing);
        Assert.Equal(missingJson.RootElement.GetProperty("error").GetProperty("message").GetString(),
            hiddenJson.RootElement.GetProperty("error").GetProperty("message").GetString());
        Assert.DoesNotContain("Privatan projekat", await hidden.Content.ReadAsStringAsync());

        using var list = await host.SendAsync(HttpMethod.Get, "/api/v1/projects", "bob");
        using var listJson = await ReadAsync(list);
        var projects = listJson.RootElement.GetProperty("projects");
        Assert.Equal(1, projects.GetArrayLength());
        Assert.Equal("Bobov projekat", projects[0].GetProperty("name").GetString());
        Assert.Equal(2, (await host.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task Anonymous_and_denied_requests_return_401_and_403_without_writes()
    {
        await using var host = await TestHost.StartAsync();
        using var anonymous = await host.SendAsync(HttpMethod.Get, "/api/v1/projects", user: null);
        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        using var denied = await host.CreateAsync("denied", "Odbijen projekat", "denied-key");
        await AssertErrorAsync(denied, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.Empty(await host.Repository.ListAsync());
        Assert.Contains(host.Audit.Events, entry => entry.ActorId == "denied" && entry.Outcome == "DENIED");
    }

    [Theory]
    [InlineData("{\"name\":\"Postrojenje A\"}", null, "Idempotency-Key")]
    [InlineData("{\"name\":\"Postrojenje A\"}", "bad,key", "Idempotency-Key")]
    [InlineData("{\"name\":\"\"}", "valid-key", "name")]
    [InlineData("{\"name\":123}", "valid-key", "$.name")]
    public async Task Invalid_input_returns_field_details_without_writes(string body, string? key, string field)
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.SendAsync(HttpMethod.Post, "/api/v1/projects", "alice", body, key);

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        using var json = await ReadAsync(response);
        var messages = json.RootElement.GetProperty("error").GetProperty("details").GetProperty(field);
        Assert.Equal(JsonValueKind.Array, messages.ValueKind);
        Assert.True(messages.GetArrayLength() > 0);
        Assert.Empty(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Malformed_json_uses_the_same_error_contract()
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.SendAsync(HttpMethod.Post, "/api/v1/projects", "alice", "{", "valid-key");

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Empty(await host.Repository.ListAsync());
    }

    [Theory]
    [InlineData("GET", "/api/v1/projects/not-a-guid", null, 404, "NOT_FOUND")]
    [InlineData("POST", "/api/v1/projects/not-a-guid/copy", null, 404, "NOT_FOUND")]
    [InlineData("POST", "/api/v1/projects", "text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    [InlineData("POST", "/api/v1/projects/11111111-1111-1111-1111-111111111111/copy", "text/plain", 415, "UNSUPPORTED_MEDIA_TYPE")]
    [InlineData("DELETE", "/api/v1/projects", null, 405, "METHOD_NOT_ALLOWED")]
    public async Task Framework_errors_use_the_shared_contract_without_writes(
        string method, string path, string? contentType, int status, string code)
    {
        await using var host = await TestHost.StartAsync();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("X-Test-User", "alice");
        if (contentType is not null)
        {
            request.Headers.Add("Idempotency-Key", "framework-error-key");
            request.Headers.Accept.ParseAdd("application/problem+json");
            request.Content = new StringContent("invalid", Encoding.UTF8, contentType);
        }

        using var response = await host.SendAsync(request);

        await AssertErrorAsync(response, (HttpStatusCode)status, code);
        if (status == 405) Assert.Contains("GET", response.Content.Headers.Allow);
        Assert.Empty(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Unrelated_routes_are_not_given_a_project_error_response()
    {
        await using var host = await TestHost.StartAsync();
        using var response = await host.SendAsync(HttpMethod.Get, "/api/v1/projects-other/not-a-guid", "alice");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("X-Correlation-ID"));
    }

    [Fact]
    public async Task Http_copy_without_transfer_service_returns_503_and_audits_failure_without_creating_a_project()
    {
        await using var host = await TestHost.StartAsync();
        var source = ProjectExamples.Create(ownerId: "alice");
        await host.Repository.SaveAsync(source, 0);
        Assert.Null(host.ConfigurationCopyPort);

        using var response = await host.SendAsync(HttpMethod.Post, $"/api/v1/projects/{source.Id:D}/copy",
            "alice", "{\"name\":\"Kopija projekta\"}", "missing-transfer-1");

        await AssertErrorAsync(response, HttpStatusCode.ServiceUnavailable, "DEPENDENCY_UNAVAILABLE");
        var correlationId = Assert.Single(response.Headers.GetValues("X-Correlation-ID"));
        Assert.False(string.IsNullOrWhiteSpace(correlationId));
        Assert.Equal(source.Id, Assert.Single(await host.Repository.ListAsync()).Id);
        var entry = Assert.Single(host.Audit.Events);
        Assert.Equal("project.copy", entry.Action);
        Assert.Equal("alice", entry.ActorId);
        Assert.Equal("FAILED", entry.Outcome);
        Assert.Equal("DEPENDENCY_UNAVAILABLE", entry.Reason);
        Assert.Equal(correlationId, entry.CorrelationId);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = await ReadAsync(response);
        var error = json.RootElement.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(Assert.Single(response.Headers.GetValues("X-Correlation-ID")),
            error.GetProperty("correlationId").GetString());
    }

    private sealed class TestHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public IProjectRepository Repository => app.Services.GetRequiredService<IProjectRepository>();
        public DevelopmentProjectAuditPort Audit => app.Services.GetRequiredService<DevelopmentProjectAuditPort>();
        public IProjectConfigurationCopyPort? ConfigurationCopyPort => app.Services.GetService<IProjectConfigurationCopyPort>();

        public static async Task<TestHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(ProjectsController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(ProjectsController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddInMemoryProjectRepository();
            // SC-01 is tested on its own here: any test user may own projects.
            builder.Services.AddSingleton<IProjectMembershipRepository, AcceptingMembershipRepository>();
            builder.Services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
            builder.Services.AddSingleton<IProjectAuthorizationPort, OwnershipAuthorizationStub>();
            builder.Services.AddSingleton<DevelopmentProjectAuditPort>();
            builder.Services.AddSingleton<IProjectAuditPort>(services => services.GetRequiredService<DevelopmentProjectAuditPort>());
            builder.Services.AddScoped<CreateProjectHandler>();
            builder.Services.AddScoped<CopyProjectHandler>();
            builder.Services.AddScoped<GetProjectHandler>();
            builder.Services.AddScoped<ListProjectsHandler>();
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
                var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new TestHost(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public Task<HttpResponseMessage> CreateAsync(string user, string name, string key) =>
            SendAsync(HttpMethod.Post, "/api/v1/projects", user, JsonSerializer.Serialize(new { name }), key);

        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request) => client.SendAsync(request);

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? user,
            string? body = null, string? key = null)
        {
            using var request = new HttpRequestMessage(method, path);
            if (user is not null) request.Headers.Add("X-Test-User", user);
            if (key is not null) request.Headers.Add("Idempotency-Key", key);
            if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            return await client.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class OwnershipAuthorizationStub(IProjectRepository repository) : IProjectAuthorizationPort
    {
        public async Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            if (action == ProjectAction.Create) return userId != "denied";
            if (projectId is null) return false;
            var project = await repository.GetAsync(projectId.Value, cancellationToken);
            return project?.Ownership.UserId == userId;
        }
    }
}
