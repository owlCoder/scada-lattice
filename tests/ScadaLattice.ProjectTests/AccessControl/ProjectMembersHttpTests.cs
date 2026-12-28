using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.AccessControl;

/// <summary>
/// GET, PUT and DELETE /api/v1/projects/{projectId}/members through the real application with the demo data:
/// in A sc12-admin is the only administrator, in B sc12-engineer is.
/// </summary>
public sealed class ProjectMembersHttpTests : IDisposable
{
    private static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    private static readonly Guid B = ProjectAccessDemoSeed.ProjectB;

    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder => builder.UseSetting("Rbac:SeedDemoData", "true"));

    private readonly HttpClient _client;

    public ProjectMembersHttpTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? userId, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (userId is not null)
        {
            var token = _factory.Services.GetRequiredService<ITokenIssuer>().Issue(userId).AccessToken;
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> ListAsync(string? userId, Guid projectId) =>
        SendAsync(HttpMethod.Get, $"/api/v1/projects/{projectId:D}/members", userId);

    private Task<HttpResponseMessage> AssignAsync(string? userId, Guid projectId, string target, string role) =>
        SendAsync(HttpMethod.Put, $"/api/v1/projects/{projectId:D}/members/{target}", userId, new { role });

    private Task<HttpResponseMessage> RemoveAsync(string? userId, Guid projectId, string target) =>
        SendAsync(HttpMethod.Delete, $"/api/v1/projects/{projectId:D}/members/{target}", userId);

    private async Task<Dictionary<string, string>> MembersAsync(Guid projectId, string admin = "sc12-admin")
    {
        using var response = await ListAsync(admin, projectId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("members").EnumerateArray().ToDictionary(
            member => member.GetProperty("userId").GetString()!, member => member.GetProperty("role").GetString()!);
    }

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("error").GetProperty("code").GetString();
    }

    [Fact]
    public async Task An_administrator_lists_the_members_and_their_roles()
    {
        var members = await MembersAsync(A);

        Assert.Equal(new Dictionary<string, string>
        {
            ["sc12-admin"] = "Administrator", ["sc12-engineer"] = "Engineer",
            ["sc12-operator"] = "Operator", ["sc12-viewer"] = "Viewer"
        }, members);
    }

    [Fact]
    public async Task Others_get_403_as_members_404_as_outsiders_and_401_without_a_token()
    {
        using var engineer = await ListAsync("sc12-engineer", A);
        using var outsider = await ListAsync("sc12-viewer", B);
        using var anonymous = await ListAsync(null, A);

        Assert.Equal(HttpStatusCode.Forbidden, engineer.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, outsider.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    [Fact]
    public async Task An_administrator_changes_a_role_and_it_applies_at_once()
    {
        using var response = await AssignAsync("sc12-admin", A, "sc12-viewer", "operator");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Operator", (await MembersAsync(A))["sc12-viewer"]);
        using var me = await SendAsync(HttpMethod.Get, $"/api/v1/projects/{A:D}/me", "sc12-viewer");
        Assert.Contains("CommandExecute", await me.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task An_administrator_adds_a_member_to_another_project_only_where_they_administer()
    {
        using var inB = await AssignAsync("sc12-engineer", B, "sc12-admin", "Viewer");
        using var inA = await AssignAsync("sc12-engineer", A, "sc12-engineer", "Administrator");

        Assert.Equal(HttpStatusCode.OK, inB.StatusCode);
        Assert.Equal("Viewer", (await MembersAsync(B, "sc12-engineer"))["sc12-admin"]);
        Assert.Equal(HttpStatusCode.Forbidden, inA.StatusCode);
        Assert.Equal("Engineer", (await MembersAsync(A))["sc12-engineer"]);
    }

    [Theory]
    [InlineData("Boss")]
    [InlineData("4")]
    [InlineData("")]
    public async Task An_unknown_role_is_rejected_with_400(string role)
    {
        using var response = await AssignAsync("sc12-admin", A, "sc12-viewer", role);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Viewer", (await MembersAsync(A))["sc12-viewer"]);
    }

    [Fact]
    public async Task An_unknown_account_is_reported_as_not_found()
    {
        using var response = await AssignAsync("sc12-admin", A, "nobody", "Viewer");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False((await MembersAsync(A)).ContainsKey("nobody"));
    }

    [Fact]
    public async Task An_administrator_removes_a_member_who_then_cannot_see_the_project()
    {
        using var removed = await RemoveAsync("sc12-admin", A, "sc12-operator");
        using var again = await RemoveAsync("sc12-admin", A, "sc12-operator");
        using var read = await SendAsync(HttpMethod.Get, $"/api/v1/projects/{A:D}", "sc12-operator");

        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        Assert.False((await MembersAsync(A)).ContainsKey("sc12-operator"));
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task A_member_who_is_not_an_administrator_cannot_change_or_remove_anyone()
    {
        using var assign = await AssignAsync("sc12-operator", A, "sc12-operator", "Administrator");
        using var remove = await RemoveAsync("sc12-operator", A, "sc12-admin");

        Assert.Equal(HttpStatusCode.Forbidden, assign.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, remove.StatusCode);
        var members = await MembersAsync(A);
        Assert.Equal("Operator", members["sc12-operator"]);
        Assert.Equal("Administrator", members["sc12-admin"]);
    }

    [Fact]
    public async Task The_last_administrator_cannot_step_down_until_there_is_another()
    {
        using var demote = await AssignAsync("sc12-admin", A, "sc12-admin", "Viewer");
        using var leave = await RemoveAsync("sc12-admin", A, "sc12-admin");

        foreach (var response in new[] { demote, leave })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal("DOMAIN_RULE", await ErrorCodeAsync(response));
        }

        Assert.Equal("Administrator", (await MembersAsync(A))["sc12-admin"]);

        // Both refusals reach the access-control audit with the domain code as the reason.
        var audit = (DevelopmentAccessControlAuditPort)_factory.Services.GetRequiredService<IAccessControlAuditPort>();
        var refused = audit.Events.Where(entry => entry.Reason == LastProjectAdministratorException.ErrorCode).ToList();
        Assert.Equal([AccessControlAuditActions.UserRoleAssign, AccessControlAuditActions.UserMemberRemove],
            refused.Select(entry => entry.Action));
        Assert.All(refused, entry =>
        {
            AccessControlAuditRules.AssertValid(entry);
            Assert.Equal(AccessControlAuditOutcomes.Failed, entry.Outcome);
            Assert.Equal("sc12-admin", entry.ActorId);
            Assert.Equal("sc12-admin", entry.ResourceId);
            Assert.Equal(A, entry.ProjectId);
        });

        using var promote = await AssignAsync("sc12-admin", A, "sc12-engineer", "Administrator");
        using var leaveNow = await RemoveAsync("sc12-admin", A, "sc12-admin");
        Assert.Equal(HttpStatusCode.OK, promote.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, leaveNow.StatusCode);
        Assert.False((await MembersAsync(A, "sc12-engineer")).ContainsKey("sc12-admin"));
    }

    private IReadOnlyList<AccessControlAuditEvent> AuditEvents =>
        ((DevelopmentAccessControlAuditPort)_factory.Services.GetRequiredService<IAccessControlAuditPort>()).Events;

    [Fact]
    public async Task A_viewers_role_change_denied_by_the_policy_is_audited_once()
    {
        using var response = await AssignAsync("sc12-viewer", A, "sc12-operator", "Administrator");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal(AccessControlAuditActions.UserRoleAssign, denial.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, denial.Outcome);
        Assert.Equal("FORBIDDEN", denial.Reason);
        Assert.Equal("sc12-viewer", denial.ActorId);
        Assert.Equal(A, denial.ProjectId);
        Assert.Equal("sc12-operator", denial.ResourceId);
        Assert.Equal(response.Headers.GetValues("X-Correlation-ID").Single(), denial.CorrelationId);
        Assert.Equal("Operator", (await MembersAsync(A))["sc12-operator"]);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task A_member_removal_without_a_token_is_audited_without_an_actor()
    {
        using var response = await RemoveAsync(null, A, "sc12-viewer");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var denial = Assert.Single(AuditEvents);
        Assert.Equal(AccessControlAuditActions.UserMemberRemove, denial.Action);
        Assert.Equal("UNAUTHENTICATED", denial.Reason);
        Assert.Null(denial.ActorId);
        Assert.Equal("sc12-viewer", denial.ResourceId);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }

    [Fact]
    public async Task An_allowed_role_change_is_audited_once_by_the_service_only()
    {
        using var response = await AssignAsync("sc12-admin", A, "sc12-viewer", "Operator");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var change = Assert.Single(AuditEvents);
        Assert.Equal(AccessControlAuditOutcomes.Succeeded, change.Outcome);
        AccessControlAuditRules.AssertAllValid(AuditEvents);
    }
}
