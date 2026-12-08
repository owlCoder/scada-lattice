using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Adapters;

public sealed class ProjectsControllerTests
{
    private const string Key = "controller-create-1";

    [Fact]
    public async Task Create_returns_201_location_and_the_saved_project_identity()
    {
        var context = new TestContext();

        var action = await context.Controller.CreateAsync(
            new CreateProjectRequest { Name = "  Postrojenje A  " }, CancellationToken.None, Key);

        var created = Assert.IsType<CreatedResult>(action.Result);
        Assert.Equal(201, created.StatusCode);
        var response = Assert.IsType<CreateProjectResponse>(created.Value);
        var stored = Assert.Single(await context.Repository.ListAsync());
        Assert.Equal(stored.Id, response.ProjectId);
        Assert.Equal($"/api/v1/projects/{stored.Id:D}", created.Location);
        Assert.Equal(1, response.ConfigVersion);
        Assert.Equal("CREATED", response.Status);
        Assert.Equal("Postrojenje A", stored.Name);
        Assert.Equal("engineer-1", stored.Ownership.UserId);
        Assert.Equal(ProjectStatus.Active, stored.Status);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal("controller-request-1", audit.CorrelationId);
    }

    [Fact]
    public async Task Successful_response_serializes_to_the_three_documented_fields()
    {
        var context = new TestContext();
        var action = await context.Controller.CreateAsync(
            new CreateProjectRequest { Name = "Postrojenje A" }, CancellationToken.None, Key);
        var created = Assert.IsType<CreatedResult>(action.Result);
        var response = Assert.IsType<CreateProjectResponse>(created.Value);

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        Assert.Equal(3, root.EnumerateObject().Count());
        Assert.Equal(response.ProjectId, root.GetProperty("projectId").GetGuid());
        Assert.Equal(1, root.GetProperty("configVersion").GetInt32());
        Assert.Equal("CREATED", root.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Forwards_request_cancellation_without_creating_a_project()
    {
        var context = new TestContext();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.Controller.CreateAsync(
            new CreateProjectRequest { Name = "Postrojenje A" }, cancellation.Token, Key));

        Assert.Empty(await context.Repository.ListAsync());
        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task Multiple_header_values_are_rejected_even_when_the_bound_value_looks_valid()
    {
        var context = new TestContext();
        context.Controller.Request.Headers["Idempotency-Key"] = new[] { Key, "another-key" };

        await Assert.ThrowsAsync<InvalidIdempotencyKeyException>(() => context.Controller.CreateAsync(
            new CreateProjectRequest { Name = "Postrojenje A" }, CancellationToken.None, Key));

        Assert.Empty(await context.Repository.ListAsync());
        Assert.Equal("IDEMPOTENCY_KEY_INVALID", Assert.Single(context.Audit.Events).Reason);
    }

    private sealed class TestContext
    {
        public InMemoryProjectRepository Repository { get; }
        public DevelopmentProjectAuthorizationPort Authorization { get; } = new();
        public DevelopmentProjectAuditPort Audit { get; } = new();
        public ProjectsController Controller { get; }

        public TestContext()
        {
            var store = new InMemoryProjectStore();
            Repository = new InMemoryProjectRepository(store);
            var httpContext = new DefaultHttpContext { TraceIdentifier = "controller-request-1" };
            httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.NameIdentifier, "engineer-1") }, "test"));

            var accessor = new ContextAccessorStub { HttpContext = httpContext };
            var handler = new CreateProjectHandler(
                Repository, new HttpCurrentUser(accessor), Authorization, Audit,
                new HttpCorrelationContext(accessor), TimeProvider.System,
                new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store)), new AcceptingMembershipRepository());
            Controller = new ProjectsController(handler)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
        }
    }

    private sealed class ContextAccessorStub : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}
