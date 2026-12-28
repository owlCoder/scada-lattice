using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Tags;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Http;

/// <summary>
/// Current values through real HTTP: routing, JSON, the SC-12 permission policy with its demo members, and the shared
/// error contract.
/// </summary>
public sealed class CurrentTagsHttpTests : IAsyncLifetime
{
    /// <summary>The lowest role of the SC-12 demo project A; not a member of project B.</summary>
    private const string Viewer = "sc12-viewer";
    private static readonly Guid Project = ProjectAccessDemoSeed.ProjectA;

    private readonly FakeTimeProvider _time = new(TagExamples.ReceivedAt);
    private readonly TagDefinition _level = TagExamples.Level(projectId: Project);
    private readonly TagDefinition _other = TagExamples.Level(projectId: Project, sourceId: TagExamples.InstanceB);
    private WebApplication _app = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _app = Build();
        await ProjectAccessDemoSeed.SeedAsync(_app.Services);
        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address) };
        await _app.Services.GetRequiredService<ITagRegistry>().AddAsync(new[] { _level, _other });
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task A_good_value_has_the_fields_of_the_telemetry_message()
    {
        await RecordAsync(TagExamples.Reading(_level, TagValue.Float(52.5), sequence: 302));
        _time.Advance(TimeSpan.FromSeconds(3));

        using var json = await GetAsync($"?instanceId={TagExamples.InstanceA}");

        Assert.Equal(Project, json.RootElement.GetProperty("projectId").GetGuid());
        Assert.Equal(_time.GetUtcNow(), json.RootElement.GetProperty("serverTime").GetDateTimeOffset());
        var tag = Assert.Single(json.RootElement.GetProperty("tags").EnumerateArray());
        Assert.Equal(_level.Id, tag.GetProperty("tagId").GetGuid());
        Assert.Equal("level", tag.GetProperty("key").GetString());
        Assert.Equal("float", tag.GetProperty("dataType").GetString());
        Assert.Equal("read", tag.GetProperty("access").GetString());
        Assert.Equal("%", tag.GetProperty("unit").GetString());
        Assert.Equal(100, tag.GetProperty("max").GetDouble());
        Assert.Equal("simulator", tag.GetProperty("sourceKind").GetString());
        Assert.Equal(TagExamples.InstanceA, tag.GetProperty("sourceId").GetGuid());
        Assert.Equal(52.5, tag.GetProperty("value").GetDouble());
        Assert.Equal("GOOD", tag.GetProperty("quality").GetString());
        Assert.Equal(302, tag.GetProperty("sequence").GetInt64());
        Assert.Equal(TagExamples.ReceivedAt, tag.GetProperty("receivedAt").GetDateTimeOffset());
        Assert.Equal(TagExamples.ReceivedAt, tag.GetProperty("measuredAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task A_bad_reading_is_shown_next_to_the_last_reliable_value()
    {
        await RecordAsync(TagExamples.Reading(_level, TagValue.Float(52.5), sequence: 1));
        await RecordAsync(TagExamples.Reading(_level, value: null, TagQuality.Bad, sequence: 2));

        using var json = await GetAsync($"?instanceId={TagExamples.InstanceA}");

        var tag = json.RootElement.GetProperty("tags")[0];
        Assert.Equal(JsonValueKind.Null, tag.GetProperty("value").ValueKind);
        Assert.Equal("BAD", tag.GetProperty("quality").GetString());
        Assert.Equal(52.5, tag.GetProperty("lastReliable").GetProperty("value").GetDouble());
    }

    /// <summary>
    /// The value of a stale tag can be a BAD one, so the screen must take the last reliable value and its age
    /// (AT-SC-07, SC-S5).
    /// </summary>
    [Fact]
    public async Task A_stale_tag_keeps_the_last_reliable_value_and_its_time()
    {
        await RecordAsync(TagExamples.Reading(_level, TagValue.Float(52.5), sequence: 1));
        await RecordAsync(TagExamples.Reading(
            _level, TagValue.Float(250), TagQuality.Bad, sequence: 2, simulatedAtSeconds: 1,
            receivedAt: TagExamples.ReceivedAt.AddSeconds(1)));
        _time.Advance(TimeSpan.FromSeconds(40));
        await _app.Services.GetServices<IHostedService>().OfType<StaleTagMonitor>().Single().CheckOnceAsync();

        using var json = await GetAsync($"?instanceId={TagExamples.InstanceA}");

        var tag = json.RootElement.GetProperty("tags")[0];
        Assert.Equal("STALE", tag.GetProperty("quality").GetString());
        Assert.Equal(250, tag.GetProperty("value").GetDouble());
        var reliable = tag.GetProperty("lastReliable");
        Assert.Equal(52.5, reliable.GetProperty("value").GetDouble());
        Assert.Equal(
            TimeSpan.FromSeconds(40),
            json.RootElement.GetProperty("serverTime").GetDateTimeOffset() - reliable.GetProperty("measuredAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Tags_of_another_project_are_never_returned()
    {
        var foreign = TagExamples.Level(projectId: ProjectAccessDemoSeed.ProjectB, sourceId: TagExamples.CsvDataset);
        await _app.Services.GetRequiredService<ITagRegistry>().AddAsync(new[] { foreign });
        await RecordAsync(TagExamples.Reading(foreign, TagValue.Float(77)));

        using var all = await GetAsync();
        using var filtered = await GetAsync($"?instanceId={foreign.SourceId}");

        Assert.Equal(
            new[] { _level.Id, _other.Id }.Order(),
            all.RootElement.GetProperty("tags").EnumerateArray().Select(tag => tag.GetProperty("tagId").GetGuid()).Order());
        Assert.Empty(filtered.RootElement.GetProperty("tags").EnumerateArray());
    }

    [Fact]
    public async Task Every_tag_is_listed_also_without_a_value()
    {
        await RecordAsync(TagExamples.Reading(_level, TagValue.Float(52.5)));

        using var json = await GetAsync();

        var tags = json.RootElement.GetProperty("tags").EnumerateArray().ToList();
        Assert.Equal(2, tags.Count);
        var silent = tags.Single(tag => tag.GetProperty("tagId").GetGuid() == _other.Id);
        foreach (var field in new[] { "value", "quality", "sequence", "simulatedAtSeconds", "receivedAt", "measuredAt", "lastReliable" })
        {
            Assert.Equal(JsonValueKind.Null, silent.GetProperty(field).ValueKind);
        }
    }

    [Fact]
    public async Task A_caller_without_access_gets_no_values()
    {
        await AssertErrorAsync(Project, user: null, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await AssertErrorAsync(Project, "stranger", HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(ProjectAccessDemoSeed.ProjectB, Viewer, HttpStatusCode.NotFound, "NOT_FOUND");
        await AssertErrorAsync(Guid.NewGuid(), Viewer, HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Fact]
    public async Task An_invalid_instance_id_is_rejected()
    {
        await AssertErrorAsync(Project, Viewer, HttpStatusCode.BadRequest, "VALIDATION_ERROR", "?instanceId=tank-01");
    }

    private async Task RecordAsync(TagReading reading)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<TagReadingRecorder>().RecordAsync(reading);
    }

    private async Task<JsonDocument> GetAsync(string query = "")
    {
        using var response = await SendAsync(Project, Viewer, query);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task AssertErrorAsync(
        Guid projectId, string? user, HttpStatusCode status, string code, string query = "")
    {
        using var response = await SendAsync(projectId, user, query);
        Assert.Equal(status, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, json.RootElement.GetProperty("error").GetProperty("code").GetString());
    }

    private async Task<HttpResponseMessage> SendAsync(Guid projectId, string? user, string query)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/projects/{projectId}/tags/current{query}");
        if (user is not null)
        {
            request.Headers.Add(HeaderAuthentication.Header, user);
        }

        return await _client.SendAsync(request);
    }

    private WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ApplicationName = typeof(CurrentTagsController).Assembly.GetName().Name
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(CurrentTagsController).Assembly);
        builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
        builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        builder.Services.AddProblemDetails();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
        builder.Services.AddSingleton<TimeProvider>(_time);
        builder.Services.AddInMemoryProjectRepository();
        builder.Services.AddInMemoryAuditRepository();
        builder.Services.AddSingleton<IAccessControlAuditPort, DevelopmentAccessControlAuditPort>();
        builder.Services.AddInMemoryTagRegistry();
        builder.Services.AddInMemoryCurrentTagValues();
        builder.Services.AddScoped<GetCurrentTagsHandler>();
        builder.Services.AddAuthentication(HeaderAuthentication.Header)
            .AddScheme<AuthenticationSchemeOptions, HeaderAuthentication>(HeaderAuthentication.Header, configureOptions: null);
        builder.Services.AddScadaAuthorization();

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    /// <summary>Signs in the user named in a header. Only this test host has it; the application uses SC-12 tokens.</summary>
    private sealed class HeaderAuthentication(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string Header = "X-Test-User";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var user = Request.Headers[Header].ToString();
            if (string.IsNullOrWhiteSpace(user))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var identity = new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, user) }, Header);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Header)));
        }
    }
}
