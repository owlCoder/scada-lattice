using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.ProjectTransfer;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.ProjectTransfer;
using ScadaLattice.ProjectTests.Support;
using ScadaLattice.Application.AccessControl;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ProjectTransferHttpTests
{
    [Fact]
    public async Task Export_then_import_through_http_creates_a_linked_copy_owned_by_the_caller()
    {
        await using var host = await TestHost.StartAsync();
        var source = await host.SeedAsync("alice", "Postrojenje A");

        using var export = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{source.Id:D}/export", "alice");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("application/json", export.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"project-{source.Id:D}.json", export.Content.Headers.ContentDisposition?.FileNameStar
            ?? export.Content.Headers.ContentDisposition?.FileName);
        var file = await export.Content.ReadAsByteArrayAsync();

        using var import = await host.SendAsync(HttpMethod.Post, "/api/v1/projects/import?name=Kopija%20A", "bob",
            new ByteArrayContent(file), "import-1");

        Assert.Equal(HttpStatusCode.Created, import.StatusCode);
        using var body = await ReadAsync(import);
        var projectId = body.RootElement.GetProperty("projectId").GetGuid();
        Assert.Equal(1, body.RootElement.GetProperty("configVersion").GetInt32());
        Assert.Equal("CREATED", body.RootElement.GetProperty("status").GetString());
        Assert.Equal($"/api/v1/projects/{projectId:D}", import.Headers.Location?.OriginalString);
        var project = await host.Repository.GetAsync(projectId);
        Assert.Equal("Kopija A", project!.Name);
        Assert.Equal("bob", project.Ownership.UserId);
        var item = Assert.Single(host.Store.Items, item => item.ProjectId == projectId);
        Assert.Equal(item.Id, Assert.Single(host.Store.Links, link => link.ProjectId == projectId).ItemId);
    }

    [Fact]
    public async Task Repeating_an_import_through_http_returns_the_same_project()
    {
        await using var host = await TestHost.StartAsync();
        var file = await host.ExportAsync("alice", "Postrojenje A");

        using var first = await host.ImportAsync("bob", file, "import-1");
        using var replay = await host.ImportAsync("bob", file, "import-1");

        Assert.Equal(HttpStatusCode.Created, replay.StatusCode);
        using var firstBody = await ReadAsync(first);
        using var replayBody = await ReadAsync(replay);
        Assert.Equal(firstBody.RootElement.GetProperty("projectId").GetGuid(), replayBody.RootElement.GetProperty("projectId").GetGuid());
        Assert.Equal(2, (await host.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task Unsupported_schema_version_returns_422_through_http_without_writes()
    {
        await using var host = await TestHost.StartAsync();
        var file = Contract("project-export.unsupported-version.json");

        using var response = await host.ImportAsync("bob", file, "import-1");

        using var error = await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE");
        var details = error.RootElement.GetProperty("error").GetProperty("details");
        Assert.Equal("UNSUPPORTED_SCHEMA_VERSION", details.GetProperty("domainCode").GetString());
        Assert.Equal("1.0", details.GetProperty("supportedVersions")[0].GetString());
        Assert.Empty(await host.Repository.ListAsync());
        var audit = Assert.Single(host.Audit.Events);
        Assert.Equal(("project.import", "FAILED"), (audit.Action, audit.Outcome));
        Assert.Equal(Assert.Single(response.Headers.GetValues("X-Correlation-ID")), audit.CorrelationId);
    }

    [Fact]
    public async Task Malformed_file_returns_400_with_field_paths()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.ImportAsync("bob", Encoding.UTF8.GetBytes("{\"format\": "), "import-1");

        using var error = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var details = error.RootElement.GetProperty("error").GetProperty("details");
        Assert.Equal("IMPORT_FORMAT_INVALID", details.GetProperty("reasonCode").GetString());
        Assert.Equal("$", details.GetProperty("errors")[0].GetProperty("path").GetString());
        Assert.Empty(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task A_file_changed_after_export_returns_422_checksum_mismatch()
    {
        await using var host = await TestHost.StartAsync();
        var text = Encoding.UTF8.GetString(await host.ExportAsync("alice", "Postrojenje A"))
            .Replace("\"Pumpa\"", "\"Ventil\"", StringComparison.Ordinal);

        using var response = await host.ImportAsync("bob", Encoding.UTF8.GetBytes(text), "import-1");

        using var error = await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE");
        Assert.Equal("CHECKSUM_MISMATCH",
            error.RootElement.GetProperty("error").GetProperty("details").GetProperty("domainCode").GetString());
        Assert.Single(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task A_body_over_the_server_limit_returns_413_without_writes()
    {
        await using var host = await TestHost.StartAsync();
        var body = new byte[ImportProjectHandler.MaxContentBytes + 1];
        Array.Fill(body, (byte)' ');

        using var response = await host.ImportAsync("bob", body, "import-1", expectContinue: true);

        using var error = await AssertErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "VALIDATION_ERROR");
        Assert.Equal("IMPORT_TOO_LARGE",
            error.RootElement.GetProperty("error").GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.Empty(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task A_browser_style_request_over_the_import_limit_receives_413_instead_of_a_reset_connection()
    {
        await using var host = await TestHost.StartAsync();
        var body = new byte[ImportProjectHandler.MaxContentBytes + 1];
        Array.Fill(body, (byte)' ');

        using var response = await host.ImportAsync("bob", body, "import-1");

        using var error = await AssertErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "VALIDATION_ERROR");
        Assert.Equal("IMPORT_TOO_LARGE",
            error.RootElement.GetProperty("error").GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.Empty(await host.Repository.ListAsync());
        Assert.Equal("IMPORT_TOO_LARGE", Assert.Single(host.Audit.Events).Reason);
    }

    [Fact]
    public async Task A_body_that_is_not_json_returns_415()
    {
        await using var host = await TestHost.StartAsync();
        var file = await host.ExportAsync("alice", "Postrojenje A");
        var content = new ByteArrayContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");

        using var response = await host.SendAsync(HttpMethod.Post, "/api/v1/projects/import", "bob", content, "import-1");

        using var _ = await AssertErrorAsync(response, HttpStatusCode.UnsupportedMediaType, "UNSUPPORTED_MEDIA_TYPE");
        Assert.Single(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Import_without_an_idempotency_key_returns_400()
    {
        await using var host = await TestHost.StartAsync();
        var file = await host.ExportAsync("alice", "Postrojenje A");

        using var response = await host.ImportAsync("bob", file, key: null);

        using var error = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Equal("IDEMPOTENCY_KEY_INVALID",
            error.RootElement.GetProperty("error").GetProperty("details").GetProperty("reasonCode").GetString());
        Assert.Single(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Importing_a_name_the_owner_already_uses_returns_409()
    {
        await using var host = await TestHost.StartAsync();
        var file = await host.ExportAsync("alice", "Postrojenje A");

        using var response = await host.ImportAsync("alice", file, "import-1");

        using var error = await AssertErrorAsync(response, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal("DUPLICATE_PROJECT_NAME",
            error.RootElement.GetProperty("error").GetProperty("details").GetProperty("domainCode").GetString());
        Assert.Single(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Anonymous_export_and_import_return_401()
    {
        await using var host = await TestHost.StartAsync();
        var source = await host.SeedAsync("alice", "Postrojenje A");

        using var export = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{source.Id:D}/export", user: null);
        using var import = await host.ImportAsync(null, Contract("project-export.valid.json"), "import-1");

        using var exportError = await AssertErrorAsync(export, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        using var importError = await AssertErrorAsync(import, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        Assert.Single(await host.Repository.ListAsync());
    }

    [Fact]
    public async Task Export_hides_other_projects_and_requires_the_export_permission()
    {
        await using var host = await TestHost.StartAsync();
        var source = await host.SeedAsync("alice", "Postrojenje A");

        using var foreign = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{source.Id:D}/export", "bob");
        using var viewer = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{source.Id:D}/export", "viewer");
        using var missing = await host.SendAsync(HttpMethod.Get, $"/api/v1/projects/{Guid.NewGuid():D}/export", "alice");

        using var foreignError = await AssertErrorAsync(foreign, HttpStatusCode.NotFound, "NOT_FOUND");
        using var viewerError = await AssertErrorAsync(viewer, HttpStatusCode.Forbidden, "FORBIDDEN");
        using var missingError = await AssertErrorAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.DoesNotContain(source.Id.ToString(), foreignError.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    private static byte[] Contract(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, "contracts", "project-export", "examples", name);
            if (File.Exists(path))
            {
                return File.ReadAllBytes(path);
            }
        }

        throw new FileNotFoundException("Contract example was not found.", name);
    }

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<JsonDocument> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var document = await ReadAsync(response);
        var error = document.RootElement.GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(Assert.Single(response.Headers.GetValues("X-Correlation-ID")), error.GetProperty("correlationId").GetString());
        return document;
    }

    private sealed class TestHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public IProjectRepository Repository => app.Services.GetRequiredService<IProjectRepository>();

        public DevelopmentProjectAuditPort Audit => app.Services.GetRequiredService<DevelopmentProjectAuditPort>();

        public TestSectionStore Store => app.Services.GetRequiredService<TestSectionStore>();

        public static async Task<TestHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(ProjectTransferController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(ProjectTransferController).Assembly);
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
            builder.Services.AddSingleton<TestSectionStore>();
            builder.Services.AddSingleton<IInMemoryTransactionParticipant>(services => services.GetRequiredService<TestSectionStore>());
            builder.Services.AddScoped<IProjectConfigSection>(services => new ItemsSection(services.GetRequiredService<TestSectionStore>()));
            builder.Services.AddScoped<IProjectConfigSection>(services => new LinksSection(services.GetRequiredService<TestSectionStore>()));
            builder.Services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
            builder.Services.AddSingleton<IProjectAuthorizationPort, OwnershipAuthorizationStub>();
            builder.Services.AddSingleton<DevelopmentProjectAuditPort>();
            builder.Services.AddSingleton<IProjectAuditPort>(services => services.GetRequiredService<DevelopmentProjectAuditPort>());
            builder.Services.AddScoped<ProjectTransferService>();
            builder.Services.AddScoped<ExportProjectHandler>();
            builder.Services.AddScoped<ImportProjectHandler>();
            var app = builder.Build();
            app.UseExceptionHandler();
            app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
            app.Use(async (context, next) =>
            {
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
                return new TestHost(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(30) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public async Task<ScadaProject> SeedAsync(string owner, string name)
        {
            var project = ProjectExamples.Create(name: name, ownerId: owner);
            await Repository.SaveAsync(project, ProjectConfigVersions.NotStored);
            var itemId = Guid.NewGuid();
            Store.Items.Add(new TestItem(project.Id, itemId, "Pumpa"));
            Store.Links.Add(new TestLink(project.Id, Guid.NewGuid(), itemId));
            return project;
        }

        public async Task<byte[]> ExportAsync(string owner, string name)
        {
            var project = await SeedAsync(owner, name);
            using var response = await SendAsync(HttpMethod.Get, $"/api/v1/projects/{project.Id:D}/export", owner);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await response.Content.ReadAsByteArrayAsync();
        }

        public Task<HttpResponseMessage> ImportAsync(string? user, byte[] file, string? key, bool expectContinue = false) =>
            SendAsync(HttpMethod.Post, "/api/v1/projects/import", user, new ByteArrayContent(file), key, expectContinue);

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? user,
            HttpContent? content = null, string? key = null, bool expectContinue = false)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.ExpectContinue = expectContinue;
            if (user is not null) request.Headers.Add("X-Test-User", user);
            if (key is not null) request.Headers.Add("Idempotency-Key", key);
            if (content is not null)
            {
                content.Headers.ContentType ??= new MediaTypeHeaderValue("application/json");
                request.Content = content;
            }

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
            if (action is ProjectAction.Create or ProjectAction.Import) return true;
            if (projectId is null) return false;
            if (action == ProjectAction.Read && userId == "viewer") return true;
            var project = await repository.GetAsync(projectId.Value, cancellationToken);
            return project?.Ownership.UserId == userId;
        }
    }
}
