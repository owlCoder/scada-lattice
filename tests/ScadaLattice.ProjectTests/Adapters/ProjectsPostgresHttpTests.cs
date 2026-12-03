using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.ProjectTests.Repository;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ProjectsPostgresHttpTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private const string Key = "postgres-http-restart-1";

    [Fact]
    public async Task Fresh_api_host_replays_http_result_from_postgres_without_creating_a_duplicate()
    {
        string connectionString;
        await using (var context = database.CreateContext())
        {
            connectionString = context.Database.GetConnectionString()!;
        }

        (Guid Id, int Version, string? Status, string? Location) first;
        await using (var original = await ApiHost.StartAsync(connectionString))
        {
            first = await CreateAsync(original.Client, "Postrojenje A");
            Assert.Equal(1, first.Version);
            Assert.Equal("CREATED", first.Status);
            Assert.Equal($"/api/v1/projects/{first.Id:D}", first.Location);
        }

        // The original host and DI container are disposed. A new host has no in-memory receipt cache.
        await using var restarted = await ApiHost.StartAsync(connectionString);
        var repeated = await CreateAsync(restarted.Client, "  Postrojenje A  ");
        Assert.Equal(first, repeated);

        using var details = await restarted.Client.GetAsync(first.Location);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var detailsJson = JsonDocument.Parse(await details.Content.ReadAsStringAsync());
        Assert.Equal(first.Id, detailsJson.RootElement.GetProperty("projectId").GetGuid());
        Assert.Equal("Postrojenje A", detailsJson.RootElement.GetProperty("name").GetString());
        Assert.Equal("postgres-http-user", detailsJson.RootElement.GetProperty("ownerId").GetString());

        using var conflictRequest = Request("Postrojenje B");
        using var conflict = await restarted.Client.SendAsync(conflictRequest);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var conflictJson = JsonDocument.Parse(await conflict.Content.ReadAsStringAsync());
        var error = conflictJson.RootElement.GetProperty("error");
        Assert.Equal("CONFLICT", error.GetProperty("code").GetString());
        Assert.Equal("IDEMPOTENCY_CONFLICT", error.GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.Equal(Assert.Single(conflict.Headers.GetValues("X-Correlation-ID")),
            error.GetProperty("correlationId").GetString());

        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.Projects.CountAsync());
        Assert.Equal(1, await verification.ProjectConfigVersions.CountAsync());
        Assert.Equal(1, await verification.ProjectIdempotencyRecords.CountAsync());
        Assert.Equal(first.Id, await verification.Projects.Select(project => project.Id).SingleAsync());
    }

    private static async Task<(Guid Id, int Version, string? Status, string? Location)> CreateAsync(
        HttpClient client, string name)
    {
        using var request = Request(name);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return (json.RootElement.GetProperty("projectId").GetGuid(),
            json.RootElement.GetProperty("configVersion").GetInt32(),
            json.RootElement.GetProperty("status").GetString(), response.Headers.Location?.OriginalString);
    }

    private static HttpRequestMessage Request(string name)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/projects");
        request.Headers.Add("Idempotency-Key", Key);
        request.Content = new StringContent(JsonSerializer.Serialize(new { name }), Encoding.UTF8, "application/json");
        return request;
    }

    private sealed class ApiHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;

        public static async Task<ApiHost> StartAsync(string connectionString)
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
            builder.Services.AddPostgresProjectRepository(connectionString);
            builder.Services.AddScoped<IProjectIdempotencyPort, PostgresProjectIdempotencyPort>();
            builder.Services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();
            builder.Services.AddSingleton<IProjectAuditPort, DevelopmentProjectAuditPort>();
            builder.Services.AddScoped<CreateProjectHandler>();
            builder.Services.AddScoped<GetProjectHandler>();
            var app = builder.Build();
            app.UseExceptionHandler();
            app.Use(async (context, next) =>
            {
                // Fixed identity is confined to the test host; the real application does not use it.
                context.User = new ClaimsPrincipal(new ClaimsIdentity(
                    new[] { new Claim(ClaimTypes.NameIdentifier, "postgres-http-user") }, "test"));
                await next(context);
            });
            app.MapControllers();
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(timeout.Token);
                var address = app.Services.GetRequiredService<IServer>().Features
                    .Get<IServerAddressesFeature>()!.Addresses.Single();
                return new ApiHost(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
