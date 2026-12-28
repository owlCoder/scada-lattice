using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>
/// perm:* policies through real HTTP: bearer token, policy, handler, demo memberships and the error body.
/// A denied request must never reach the endpoint, which counts every execution.
/// </summary>
public sealed class ProjectPermissionPolicyHttpTests : IAsyncLifetime
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private WebApplication _app = null!;
    private HttpClient _client = null!;
    private int _commands;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddProblemDetails();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
        builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<ICredentialStore, InMemoryCredentialStore>();
        builder.Services.AddSingleton<IAccessControlAuditPort, DevelopmentAccessControlAuditPort>();
        builder.Services.AddInMemoryProjectRepository();
        builder.Services.AddScadaAuthentication(builder.Configuration, builder.Environment);
        builder.Services.AddScadaAuthorization();

        _app = builder.Build();
        await ProjectAccessDemoSeed.SeedAsync(_app.Services);
        _app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
        _app.UseAuthentication();
        _app.UseAuthorization();

        _app.MapPost("/api/v1/projects/{projectId:guid}/commands", () =>
        {
            Interlocked.Increment(ref _commands);
            return Results.Ok();
        }).RequireAuthorization(PolicyNames.For(Permission.CommandExecute));
        _app.MapPost("/api/v1/projects/{projectId:guid}/screens/{screenId}/publish", () => Results.Ok())
            .RequireAuthorization(PolicyNames.For(Permission.ScreenEdit))
            .WithMetadata(new AuditActionAttribute("screen.publish"));
        _app.MapGet("/api/v1/projects/no-project/commands", () => Results.Ok())
            .RequireAuthorization(PolicyNames.For(Permission.ProjectRead));
        _app.MapGet("/api/v1/projects/signed-in", () => Results.Ok());
        _app.MapGet("/api/v1/projects/public", [AllowAnonymous] () => Results.Ok());

        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        _client = new HttpClient { BaseAddress = new Uri(address), Timeout = TimeSpan.FromSeconds(10) };
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? userId)
    {
        var request = new HttpRequestMessage(method, path);
        if (userId is not null)
        {
            var token = _app.Services.GetRequiredService<ITokenIssuer>().Issue(userId).AccessToken;
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return _client.SendAsync(request);
    }

    private IReadOnlyList<AccessControlAuditEvent> AuditEvents =>
        ((DevelopmentAccessControlAuditPort)_app.Services.GetRequiredService<IAccessControlAuditPort>()).Events;

    private static async Task<string?> CorrelationIdAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var fromBody = body.RootElement.GetProperty("error").GetProperty("correlationId").GetString();
        Assert.Equal(fromBody, response.Headers.GetValues("X-Correlation-ID").Single());
        return fromBody;
    }

    private Task<HttpResponseMessage> CommandAsync(string? userId, Guid projectId) =>
        SendAsync(HttpMethod.Post, $"/api/v1/projects/{projectId:D}/commands", userId);

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("error").GetProperty("code").GetString();
    }

    [Fact]
    public async Task A_viewer_gets_403_and_the_command_never_runs()
    {
        using var response = await CommandAsync("sc12-viewer", A);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("FORBIDDEN", await ErrorCodeAsync(response));
        Assert.Equal(0, _commands);
    }

    [Fact]
    public async Task An_operator_runs_the_command()
    {
        using var response = await CommandAsync("sc12-operator", A);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, _commands);
    }

    [Fact]
    public async Task The_same_user_is_operator_in_A_and_viewer_in_B()
    {
        using var inA = await CommandAsync("sc12-operator", A);
        using var inB = await CommandAsync("sc12-operator", B);

        Assert.Equal(HttpStatusCode.OK, inA.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, inB.StatusCode);
        Assert.Equal(1, _commands);
    }

    [Theory]
    [InlineData("sc12-viewer")]   // not a member of B
    [InlineData("nobody")]        // signed in, member of nothing
    public async Task A_non_member_gets_404_as_if_the_project_did_not_exist(string userId)
    {
        using var foreign = await CommandAsync(userId, B);
        using var missing = await CommandAsync(userId, Guid.NewGuid());

        foreach (var response in new[] { foreign, missing })
        {
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("NOT_FOUND", await ErrorCodeAsync(response));
        }

        Assert.Equal(0, _commands);
    }

    [Fact]
    public async Task Without_a_token_the_answer_is_401()
    {
        using var response = await CommandAsync(null, A);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("UNAUTHENTICATED", await ErrorCodeAsync(response));
        Assert.Equal(0, _commands);
    }

    [Fact]
    public async Task A_permission_policy_on_a_route_without_a_project_denies_with_404()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/projects/no-project/commands", "sc12-admin");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task An_endpoint_without_any_attribute_still_requires_sign_in()
    {
        using var anonymous = await SendAsync(HttpMethod.Get, "/api/v1/projects/signed-in", null);
        using var signedIn = await SendAsync(HttpMethod.Get, "/api/v1/projects/signed-in", "nobody");

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    [Fact]
    public async Task Only_an_explicitly_public_endpoint_is_open()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/projects/public", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_revoked_role_applies_to_the_next_request_with_the_same_token()
    {
        var token = _app.Services.GetRequiredService<ITokenIssuer>().Issue("sc12-operator").AccessToken;
        async Task<HttpStatusCode> SendWithTokenAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/projects/{A:D}/commands");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _client.SendAsync(request);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await SendWithTokenAsync());

        await using (var scope = _app.Services.CreateAsyncScope())
        {
            var memberships = scope.ServiceProvider.GetRequiredService<IProjectMembershipRepository>();
            await memberships.AssignRoleAsync(new ProjectMembership("sc12-operator", A, RoleType.Viewer));
        }

        Assert.Equal(HttpStatusCode.Forbidden, await SendWithTokenAsync());
        Assert.Equal(1, _commands);
    }

    // SC-12 / AT-SC-04: a request the policy denies never reaches the endpoint, so the result handler records it,
    // exactly once, with the correlation id of the response.

    [Fact]
    public async Task A_viewers_denied_command_is_audited_once_with_the_response_correlation_id()
    {
        using var response = await CommandAsync("sc12-viewer", A);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal("command.execute", denial.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, denial.Outcome);
        Assert.Equal("FORBIDDEN", denial.Reason);
        Assert.Equal("sc12-viewer", denial.ActorId);
        Assert.Equal(A, denial.ProjectId);
        Assert.Null(denial.ResourceId);
        Assert.Equal(await CorrelationIdAsync(response), denial.CorrelationId);
        Assert.Equal(0, _commands);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task A_denial_without_a_token_is_audited_without_an_actor()
    {
        using var response = await CommandAsync(null, A);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal("command.execute", denial.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, denial.Outcome);
        Assert.Equal("UNAUTHENTICATED", denial.Reason);
        Assert.Null(denial.ActorId);
        Assert.Equal(A, denial.ProjectId);
        Assert.Equal(await CorrelationIdAsync(response), denial.CorrelationId);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task A_non_members_request_is_audited_as_failed_project_not_found()
    {
        using var response = await CommandAsync("sc12-viewer", B);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal(AccessControlAuditOutcomes.Failed, denial.Outcome);
        Assert.Equal("PROJECT_NOT_FOUND", denial.Reason);
        Assert.Equal("sc12-viewer", denial.ActorId);
        Assert.Equal(B, denial.ProjectId);
        Assert.Equal(await CorrelationIdAsync(response), denial.CorrelationId);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task A_route_without_a_project_is_audited_without_a_project_id()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/projects/no-project/commands", "sc12-admin");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal("project.read", denial.Action);
        Assert.Null(denial.ProjectId);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task An_endpoint_names_its_own_audit_action_and_the_resource_comes_from_the_route()
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/projects/{A:D}/screens/main-screen/publish", "sc12-operator");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal("screen.publish", denial.Action);
        Assert.Equal("main-screen", denial.ResourceId);
        Assert.Equal(A, denial.ProjectId);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task An_allowed_request_and_a_sign_in_only_denial_write_no_audit_event()
    {
        using var allowed = await CommandAsync("sc12-operator", A);
        using var signInOnly = await SendAsync(HttpMethod.Get, "/api/v1/projects/signed-in", null);

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, signInOnly.StatusCode);
        Assert.Empty(AuditEvents);
    }

    [Fact]
    public async Task The_token_never_reaches_the_audit()
    {
        var token = _app.Services.GetRequiredService<ITokenIssuer>().Issue("sc12-viewer").AccessToken;
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/projects/{A:D}/commands");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Single(AuditEvents);
        AccessControlAuditRules.AssertContainsNone(AuditEvents, token);
    }
}
