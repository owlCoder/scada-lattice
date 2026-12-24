using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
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
using ScadaLattice.Adapters.Rest.Datasets;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;

namespace ScadaLattice.DatasetTests.Http;

/// <summary>
/// Dataset import and replay through real HTTP (SC-11): the multipart form, the mapping JSON, the shared error
/// contract, the background service that ticks the replays and the same registration the application uses.
/// </summary>
public sealed class DatasetsHttpTests
{
    private const string Alice = "alice";
    private const string Datasets = "/api/v1/datasets";

    private const string Mapping = """
        {
          "schemaVersion": "1.0",
          "columns": [
            { "column": "timestamp", "role": "timestamp" },
            { "column": "level", "role": "value", "tagKey": "tank.level", "type": "float", "unit": "%", "min": 0, "max": 100 },
            { "column": "flow", "role": "value", "tagKey": "tank.flow", "type": "float", "unit": "m3/s", "min": 0 },
            { "column": "attack", "role": "label" }
          ]
        }
        """;

    [Fact]
    public async Task Import_StoresTheDatasetAndItsTags_AndReportsTheSkippedRow()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.ImportAsync(Alice, projectId, "invalid-timestamp.csv");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadAsync(response);
        var datasetId = json.RootElement.GetProperty("datasetId").GetGuid();
        Assert.Equal(ProjectConfigVersions.Initial + 1, json.RootElement.GetProperty("projectConfigVersion").GetInt32());
        var report = json.RootElement.GetProperty("report");
        Assert.Equal(2, report.GetProperty("validRowCount").GetInt32());
        Assert.Equal(1, report.GetProperty("skippedRowCount").GetInt32());
        Assert.Equal("INVALID_TIMESTAMP", report.GetProperty("rowIssues")[0].GetProperty("kind").GetString());
        Assert.Equal(Sha256Of("invalid-timestamp.csv"), report.GetProperty("sha256").GetString());

        using var list = await host.SendAsync(HttpMethod.Get, $"{Datasets}?projectId={projectId:D}", Alice);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var listJson = await ReadAsync(list);
        var listed = listJson.RootElement.GetProperty("datasets");
        Assert.Equal(1, listed.GetArrayLength());
        Assert.Equal(datasetId, listed[0].GetProperty("datasetId").GetGuid());
        Assert.Equal("invalid-timestamp.csv", listed[0].GetProperty("fileName").GetString());
        Assert.Equal("timestamp", listed[0].GetProperty("timestampColumn").GetString());

        var tags = await host.Tags.ListAsync(projectId, datasetId);
        Assert.Equal(new[] { "tank.flow", "tank.level" }, tags.Select(tag => tag.Key).Order(StringComparer.Ordinal));
        Assert.All(tags, tag => Assert.Equal(TagSourceKind.Csv, tag.SourceKind));
    }

    [Fact]
    public async Task Import_ColumnThatIsNotMapped_IsAWarning_AndTheDatasetIsStored()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.ImportAsync(Alice, projectId, "unknown-column.csv");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await ReadAsync(response);
        var warning = json.RootElement.GetProperty("report").GetProperty("mappingWarnings")[0];
        Assert.Equal("UNMAPPED_COLUMN", warning.GetProperty("code").GetString());
        Assert.Equal("pressure", warning.GetProperty("column").GetString());
    }

    [Fact]
    public async Task Import_MappingOfAColumnTheFileDoesNotHave_Is422_AndStoresNothing()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        var mapping = Mapping.Replace("\"column\": \"flow\"", "\"column\": \"temperature\"", StringComparison.Ordinal);

        using var response = await host.ImportAsync(Alice, projectId, "valid.csv", mapping);

        using var json = await AssertErrorAsync(response, HttpStatusCode.UnprocessableEntity, "DOMAIN_RULE");
        var details = json.RootElement.GetProperty("error").GetProperty("details");
        Assert.Equal("DATASET_MAPPING_INVALID", details.GetProperty("domainCode").GetString());
        Assert.Contains(
            details.GetProperty("errors").EnumerateArray(),
            error => error.GetProperty("code").GetString() == "MAPPED_COLUMN_MISSING");
        await host.AssertNothingStoredAsync(projectId);
    }

    [Theory]
    [InlineData("not json", "mapping")]
    [InlineData("""{ "schemaVersion": "2.0", "columns": [] }""", "mapping.schemaVersion")]
    [InlineData("""{ "schemaVersion": "1.0", "columns": [ { "column": "level", "role": "sensor" } ] }""", "mapping.columns[0].role")]
    public async Task Import_MappingThatIsNotAMappingDocument_Is400WithTheField(string mapping, string field)
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");

        using var response = await host.ImportAsync(Alice, projectId, "valid.csv", mapping);

        using var json = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        var details = json.RootElement.GetProperty("error").GetProperty("details");
        Assert.Equal("DATASET_REQUEST_INVALID", details.GetProperty("reasonCode").GetString());
        Assert.Equal(field, details.GetProperty("field").GetString());
        await host.AssertNothingStoredAsync(projectId);
    }

    [Fact]
    public async Task Import_WithoutIdentity_Is401_AndForAProjectOfAnotherUser_Is404()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Privatan projekat");

        using var anonymous = await host.ImportAsync(user: null, projectId, "valid.csv");
        using var bob = await host.ImportAsync("bob", projectId, "valid.csv");
        using var bobList = await host.SendAsync(HttpMethod.Get, $"{Datasets}?projectId={projectId:D}", "bob");

        await AssertErrorAsync(anonymous, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await AssertErrorAsync(bob, HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(bobList, HttpStatusCode.NotFound, "NOT_FOUND");
        await host.AssertNothingStoredAsync(projectId);
    }

    // The check of SC-11, over HTTP: the dataset plays to its end, its tags carry the last row, and the stored
    // file is byte for byte the one that was uploaded.
    [Fact]
    public async Task Replay_PlaysTheWholeDataset_AndLeavesTheFileUnchanged()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        var datasetId = await host.ImportValidAsync(projectId);

        using var start = await host.SendAsync(
            HttpMethod.Post, $"{Datasets}/{datasetId:D}/replay/start", Alice, StartBody(projectId, speed: 60));
        Assert.Equal(HttpStatusCode.OK, start.StatusCode);
        using (var started = await ReadAsync(start))
        {
            Assert.Equal("RUNNING", started.RootElement.GetProperty("state").GetString());
            Assert.Equal(60, started.RootElement.GetProperty("speed").GetInt32());
        }

        using var finished = await host.WaitForStateAsync(projectId, datasetId, "FINISHED");
        var readings = finished.RootElement.GetProperty("latestReadings");
        Assert.Equal(
            new[] { "tank.flow", "tank.level" },
            readings.EnumerateArray().Select(reading => reading.GetProperty("tagKey").GetString()));
        Assert.All(readings.EnumerateArray(), reading => Assert.Equal("GOOD", reading.GetProperty("quality").GetString()));
        Assert.True(finished.RootElement.GetProperty("cursorRow").GetInt64() > 0);

        Assert.Equal(Sha256Of("valid.csv"), host.Files.ComputeSha256(datasetId));
    }

    [Fact]
    public async Task Replay_PauseResumeStopAndStartAgain_FollowTheReplayStates()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        var datasetId = await host.ImportValidAsync(projectId);
        var replay = $"{Datasets}/{datasetId:D}/replay";

        // At real time the twelve seconds of valid.csv outlast the test.
        using var start = await host.SendAsync(HttpMethod.Post, $"{replay}/start", Alice, StartBody(projectId, speed: 1));
        Assert.Equal("RUNNING", await StateAsync(start));

        using var pause = await host.SendAsync(HttpMethod.Post, $"{replay}/pause?projectId={projectId:D}", Alice);
        Assert.Equal("PAUSED", await StateAsync(pause));

        using var startWhilePaused = await host.SendAsync(HttpMethod.Post, $"{replay}/start", Alice, StartBody(projectId, speed: 1));
        using (var conflict = await AssertErrorAsync(startWhilePaused, HttpStatusCode.Conflict, "CONFLICT"))
        {
            var details = conflict.RootElement.GetProperty("error").GetProperty("details");
            Assert.Equal("REPLAY_STATE_INVALID", details.GetProperty("domainCode").GetString());
            Assert.Equal("PAUSED", details.GetProperty("state").GetString());
        }

        using var resume = await host.SendAsync(HttpMethod.Post, $"{replay}/resume?projectId={projectId:D}", Alice);
        Assert.Equal("RUNNING", await StateAsync(resume));

        using var stop = await host.SendAsync(HttpMethod.Post, $"{replay}/stop?projectId={projectId:D}", Alice);
        Assert.Equal("STOPPED", await StateAsync(stop));

        using var stopAgain = await host.SendAsync(HttpMethod.Post, $"{replay}/stop?projectId={projectId:D}", Alice);
        await AssertErrorAsync(stopAgain, HttpStatusCode.Conflict, "CONFLICT");

        using var startAgain = await host.SendAsync(HttpMethod.Post, $"{replay}/start", Alice, StartBody(projectId, speed: 10));
        Assert.Equal("RUNNING", await StateAsync(startAgain));

        using var finalStop = await host.SendAsync(HttpMethod.Post, $"{replay}/stop?projectId={projectId:D}", Alice);
        Assert.Equal("STOPPED", await StateAsync(finalStop));
        Assert.Equal(Sha256Of("valid.csv"), host.Files.ComputeSha256(datasetId));
    }

    [Fact]
    public async Task Replay_OfADatasetThatWasNeverStarted_Is404_AndAnUnknownSpeed_Is400()
    {
        await using var host = await TestHost.StartAsync();
        var projectId = await host.AddProjectAsync(Alice, "Postrojenje A");
        var datasetId = await host.ImportValidAsync(projectId);

        using var status = await host.SendAsync(HttpMethod.Get, $"{Datasets}/{datasetId:D}/replay?projectId={projectId:D}", Alice);
        using var pause = await host.SendAsync(HttpMethod.Post, $"{Datasets}/{datasetId:D}/replay/pause?projectId={projectId:D}", Alice);
        using var speed = await host.SendAsync(
            HttpMethod.Post, $"{Datasets}/{datasetId:D}/replay/start", Alice, StartBody(projectId, speed: 5));
        using var otherDataset = await host.SendAsync(
            HttpMethod.Post, $"{Datasets}/{Guid.NewGuid():D}/replay/start", Alice, StartBody(projectId, speed: 1));

        using (var json = await AssertErrorAsync(status, HttpStatusCode.NotFound, "NOT_FOUND"))
        {
            Assert.Equal("REPLAY_NOT_STARTED", json.RootElement.GetProperty("error").GetProperty("details").GetProperty("domainCode").GetString());
        }

        await AssertErrorAsync(pause, HttpStatusCode.NotFound, "NOT_FOUND");
        using (var json = await AssertErrorAsync(speed, HttpStatusCode.BadRequest, "VALIDATION_ERROR"))
        {
            Assert.Equal("speed", json.RootElement.GetProperty("error").GetProperty("details").GetProperty("field").GetString());
        }

        using (var json = await AssertErrorAsync(otherDataset, HttpStatusCode.NotFound, "NOT_FOUND"))
        {
            Assert.Equal("DATASET_NOT_FOUND", json.RootElement.GetProperty("error").GetProperty("details").GetProperty("domainCode").GetString());
        }
    }

    private static string StartBody(Guid projectId, int speed) =>
        JsonSerializer.Serialize(new { projectId, speed });

    private static string TestFile(string fileName) => Path.Combine(AppContext.BaseDirectory, "TestData", fileName);

    private static string Sha256Of(string fileName) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(TestFile(fileName)))).ToLowerInvariant();

    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private static async Task<string?> StateAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await ReadAsync(response);
        return json.RootElement.GetProperty("state").GetString();
    }

    private static async Task<JsonDocument> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var json = await ReadAsync(response);
        Assert.Equal(code, json.RootElement.GetProperty("error").GetProperty("code").GetString());
        return json;
    }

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

    private sealed class TestHost(WebApplication app, HttpClient client, string storageRoot) : IAsyncDisposable
    {
        public ITagLookup Tags => app.Services.GetRequiredService<ITagLookup>();

        public IDatasetFileStore Files => app.Services.GetRequiredService<IDatasetFileStore>();

        private IProjectRepository Projects => app.Services.GetRequiredService<IProjectRepository>();

        public static async Task<TestHost> StartAsync()
        {
            var storageRoot = Path.Combine(Path.GetTempPath(), "scada-lattice-http-" + Guid.NewGuid().ToString("N"));
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(DatasetsController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(DatasetsController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
            builder.Services.AddSingleton<IProjectAuthorizationPort, OwnerOnlyAuthorization>();

            // The same lines as in Program.cs, in the same order.
            builder.Services.AddInMemoryProjectRepository();
            builder.Services.AddInMemoryTagRegistry();
            builder.Services.AddDatasetApi(storageRoot);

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
                    new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) },
                    storageRoot);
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
            var createdAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
            var project = ScadaProject.Create(id, name, owner, owner, createdAt, ProjectConfigChangeReason.Created);
            await Projects.SaveAsync(project, ProjectConfigVersions.NotStored);
            return id;
        }

        public async Task<HttpResponseMessage> ImportAsync(string? user, Guid projectId, string fileName, string mapping = Mapping)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{Datasets}/import");
            if (user is not null)
            {
                request.Headers.Add("X-Test-User", user);
            }

            var file = new ByteArrayContent(await File.ReadAllBytesAsync(TestFile(fileName)));
            file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
            request.Content = new MultipartFormDataContent
            {
                { new StringContent(projectId.ToString("D")), "projectId" },
                { new StringContent(mapping, Encoding.UTF8), "mapping" },
                { file, "file", fileName }
            };

            return await client.SendAsync(request);
        }

        public async Task<Guid> ImportValidAsync(Guid projectId)
        {
            using var response = await ImportAsync(Alice, projectId, "valid.csv");
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            using var json = await ReadAsync(response);
            return json.RootElement.GetProperty("datasetId").GetGuid();
        }

        /// <summary>Asks for the replay until it reaches the state; the background service plays it meanwhile.</summary>
        public async Task<JsonDocument> WaitForStateAsync(Guid projectId, Guid datasetId, string state)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                using var response = await SendAsync(
                    HttpMethod.Get, $"{Datasets}/{datasetId:D}/replay?projectId={projectId:D}", Alice);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var json = await ReadAsync(response);
                if (json.RootElement.GetProperty("state").GetString() == state)
                {
                    return json;
                }

                json.Dispose();
                Assert.True(DateTime.UtcNow < deadline, $"The replay did not reach {state} in time.");
                await Task.Delay(50);
            }
        }

        public async Task AssertNothingStoredAsync(Guid projectId)
        {
            Assert.Empty(await app.Services.GetRequiredService<IDatasetRepository>().ListAsync(projectId));
            Assert.Empty(await Tags.ListAsync(projectId));
            Assert.Equal(ProjectConfigVersions.Initial, (await Projects.GetAsync(projectId))!.ConfigVersion);
        }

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

            if (Directory.Exists(storageRoot))
            {
                // A stored dataset file is read-only, and Windows refuses to delete it until that is cleared.
                foreach (var file in Directory.EnumerateFiles(storageRoot, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(storageRoot, recursive: true);
            }
        }
    }
}