using System.Net;
using System.Security.Claims;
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
using ScadaLattice.Adapters.Rest.Events;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Audit;
using ScadaLattice.Application.Projects;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;

namespace ScadaLattice.AuditTests.Adapters;

public sealed class EventsHttpTests
{
    private const string Reader = "reader-1";
    private static readonly Guid ProjectId = AuditExamples.IdEndingIn(100);
    private static readonly Guid OtherProjectId = AuditExamples.IdEndingIn(200);
    private static readonly Guid InstanceId = AuditExamples.IdEndingIn(300);

    // Events 1 to 4 belong to the reader's project, one minute apart. Event 5 belongs to another user's project.
    private static readonly AuditEvent[] Stored =
    {
        AuditExamples.Create(AuditExamples.IdEndingIn(1), AuditExamples.OccurredAt, AuditCategory.Configuration,
            "project.create", correlationId: "req-a", actorId: "engineer-1", projectId: ProjectId),
        AuditExamples.Create(AuditExamples.IdEndingIn(2), AuditExamples.OccurredAt.AddMinutes(1), AuditCategory.Process,
            "instance.start", correlationId: "req-b", actorId: "operator-1", projectId: ProjectId, instanceId: InstanceId),
        AuditExamples.Create(AuditExamples.IdEndingIn(3), AuditExamples.OccurredAt.AddMinutes(2), AuditCategory.Process,
            "command.execute", AuditOutcome.Denied, "req-c", "viewer-1", ProjectId, InstanceId, reason: "FORBIDDEN"),
        AuditExamples.Create(AuditExamples.IdEndingIn(4), AuditExamples.OccurredAt.AddMinutes(3), AuditCategory.Security,
            "user.role.assign", correlationId: "req-d", actorId: "operator-1", projectId: ProjectId),
        AuditExamples.Create(AuditExamples.IdEndingIn(5), AuditExamples.OccurredAt.AddMinutes(4), AuditCategory.Process,
            "instance.start", correlationId: "req-b", actorId: "operator-1", projectId: OtherProjectId, instanceId: InstanceId)
    };

    [Theory]
    [InlineData("", new[] { 4, 3, 2, 1 })]
    [InlineData("&category=PROCESS", new[] { 3, 2 })]
    [InlineData("&category=CONFIGURATION", new[] { 1 })]
    [InlineData("&actorId=operator-1", new[] { 4, 2 })]
    [InlineData("&instanceId=00000000-0000-0000-0000-000000000300", new[] { 3, 2 })]
    [InlineData("&correlationId=req-b", new[] { 2 })]
    [InlineData("&from=2026-10-08T12:02:00Z", new[] { 4, 3 })]
    [InlineData("&to=2026-10-08T12:02:00Z", new[] { 2, 1 })]
    [InlineData("&from=2026-10-08T14:01:00%2B02:00&to=2026-10-08T12:03:00Z", new[] { 3, 2 })]
    [InlineData("&category=PROCESS&actorId=operator-1&from=2026-10-08T12:00:00Z", new[] { 2 })]
    [InlineData("&actorId=nobody", new int[0])]
    [InlineData("&category=&actorId=&page=", new[] { 4, 3, 2, 1 })]
    public async Task Filters_select_events_of_the_requested_project(string filters, int[] expected)
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.GetAsync($"?projectId={ProjectId}{filters}", Reader);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await ReadAsync(response);
        Assert.Equal(expected.Select(AuditExamples.IdEndingIn), EventIds(json));
        Assert.Equal(expected.Length, json.GetProperty("totalCount").GetInt32());
        Assert.Equal(1, json.GetProperty("page").GetInt32());
        Assert.Equal(50, json.GetProperty("pageSize").GetInt32());
    }

    [Theory]
    [InlineData(1, new[] { 4, 3, 2 })]
    [InlineData(2, new[] { 1 })]
    [InlineData(3, new int[0])]
    public async Task Pages_split_the_result_and_keep_the_total(int page, int[] expected)
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.GetAsync($"?projectId={ProjectId}&page={page}&pageSize=3", Reader);

        var json = await ReadAsync(response);
        Assert.Equal(expected.Select(AuditExamples.IdEndingIn), EventIds(json));
        Assert.Equal(4, json.GetProperty("totalCount").GetInt32());
        Assert.Equal(page, json.GetProperty("page").GetInt32());
        Assert.Equal(3, json.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Category_and_outcome_are_uppercase_and_missing_values_are_null()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.GetAsync($"?projectId={ProjectId}&correlationId=req-c", Reader);

        var item = Assert.Single((await ReadAsync(response)).GetProperty("items").EnumerateArray());
        Assert.Equal("PROCESS", item.GetProperty("category").GetString());
        Assert.Equal("DENIED", item.GetProperty("outcome").GetString());
        Assert.Equal("FORBIDDEN", item.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("previousState").ValueKind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?projectId=")]
    [InlineData("?projectId=abc")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000000")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&category=OTHER")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&page=0")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&pageSize=201")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&page=42949673&pageSize=100")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&actorId=%00")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&correlationId=a%00b")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&from=yesterday")]
    [InlineData("?projectId=00000000-0000-0000-0000-000000000100&from=2026-10-09&to=2026-10-08")]
    public async Task Unusable_query_is_a_validation_error(string queryString)
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.GetAsync(queryString, Reader);

        var error = await AssertErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_ERROR");
        Assert.Equal("AUDIT_QUERY_INVALID", error.GetProperty("details").GetProperty("reasonCode").GetString());
    }

    [Fact]
    public async Task Anonymous_request_is_unauthenticated()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.GetAsync($"?projectId={ProjectId}", user: null);

        await AssertErrorAsync(response, HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Fact]
    public async Task Another_users_project_answers_exactly_like_a_missing_one()
    {
        await using var host = await TestHost.StartAsync();

        using var foreign = await host.GetAsync($"?projectId={OtherProjectId}", Reader);
        using var missing = await host.GetAsync($"?projectId={Guid.NewGuid()}", Reader);

        var foreignError = await AssertErrorAsync(foreign, HttpStatusCode.NotFound, "NOT_FOUND");
        var missingError = await AssertErrorAsync(missing, HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(missingError.GetProperty("message").GetString(), foreignError.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Events_cannot_be_written_through_the_api()
    {
        await using var host = await TestHost.StartAsync();

        using var response = await host.SendAsync(HttpMethod.Post, $"?projectId={ProjectId}", Reader);

        await AssertErrorAsync(response, HttpStatusCode.MethodNotAllowed, "METHOD_NOT_ALLOWED");
    }

    private static IEnumerable<Guid> EventIds(JsonElement json) =>
        json.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("eventId").GetGuid());

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    private static async Task<JsonElement> AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = (await ReadAsync(response)).GetProperty("error");
        Assert.Equal(code, error.GetProperty("code").GetString());
        Assert.Equal(
            Assert.Single(response.Headers.GetValues("X-Correlation-ID")),
            error.GetProperty("correlationId").GetString());
        return error;
    }

    private sealed class TestHost(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public static async Task<TestHost> StartAsync()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = "Development",
                ApplicationName = typeof(EventsController).Assembly.GetName().Name
            });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            builder.Services.AddControllers().AddApplicationPart(typeof(EventsController).Assembly);
            builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
            builder.Services.AddProblemDetails();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
            builder.Services.AddInMemoryAuditRepository();
            builder.Services.AddSingleton<IProjectAuthorizationPort, OnlyReaderProjectStub>();
            builder.Services.AddScoped<SearchAuditEventsHandler>();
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
                var repository = app.Services.GetRequiredService<IAuditEventRepository>();
                foreach (var auditEvent in Stored)
                {
                    await repository.AppendAsync(auditEvent);
                }

                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await app.StartAsync(timeout.Token);
                var address = app.Services.GetRequiredService<IServer>()
                    .Features.Get<IServerAddressesFeature>()!.Addresses.Single();
                return new TestHost(app, new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) });
            }
            catch
            {
                await app.DisposeAsync();
                throw;
            }
        }

        public Task<HttpResponseMessage> GetAsync(string queryString, string? user) =>
            SendAsync(HttpMethod.Get, queryString, user);

        public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string queryString, string? user)
        {
            using var request = new HttpRequestMessage(method, "/api/v1/events" + queryString);
            if (user is not null)
            {
                request.Headers.Add("X-Test-User", user);
            }

            return await client.SendAsync(request);
        }

        public async ValueTask DisposeAsync()
        {
            client.Dispose();
            await app.DisposeAsync();
        }
    }

    private sealed class OnlyReaderProjectStub : IProjectAuthorizationPort
    {
        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(userId == Reader && action == ProjectAction.Read && projectId == ProjectId);
    }
}
