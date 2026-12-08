using System.Security.Claims;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Application.AccessControl;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5271");
var token = Environment.GetEnvironmentVariable("SC01_E2E_TOKEN") ?? throw new InvalidOperationException("Missing test token.");
var connection = Environment.GetEnvironmentVariable("SC01_E2E_DATABASE");
var services = builder.Services;
services.AddControllers().AddApplicationPart(typeof(ProjectsController).Assembly);
services.ConfigureOptions<ConfigureApiBehaviorOptions>();
services.AddHttpContextAccessor();
services.AddExceptionHandler<ApiExceptionHandler>();
services.AddProblemDetails();
services.AddScoped<ICurrentUser, HttpCurrentUser>();
services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
services.AddSingleton(TimeProvider.System);
services.AddScoped<CreateProjectHandler>();
services.AddScoped<GetProjectHandler>();
services.AddScoped<ListProjectsHandler>();
services.AddScoped<CopyProjectHandler>();
services.AddScoped<ImportProjectHandler>();
services.AddScoped<ExportProjectHandler>();
services.AddScoped<ProjectTransferService>();
services.AddScoped<IProjectConfigurationCopyPort, ProjectConfigurationCopyService>();
services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();
services.AddSingleton<IProjectAuditPort, DevelopmentProjectAuditPort>();
if (string.IsNullOrEmpty(connection))
{
    services.AddInMemoryProjectRepository();
    services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
}
else
{
    services.AddPostgresProjectRepository(connection);
    services.AddScoped<IProjectIdempotencyPort, PostgresProjectIdempotencyPort>();
}
// SC-01 end-to-end runs without SC-12 accounts: the random e2e actor may own projects.
services.AddSingleton<IProjectMembershipRepository, AcceptingMembershipRepository>();
var app = builder.Build();
if (!string.IsNullOrEmpty(connection)) await app.Services.MigrateProjectDatabaseAsync();
var actor = "e2e-" + Guid.NewGuid().ToString("N");
app.UseExceptionHandler();
app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);
app.Use(async (context, next) =>
{
    if (context.Request.Headers["X-SC01-Test"].ToString() == token)
    {
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor)], "sc01-e2e"));
    }
    await next();
});
app.MapGet("/ready", () => Results.Ok());
app.MapControllers();
await app.RunAsync();

/// <summary>Every account exists; memberships are kept only in memory.</summary>
internal sealed class AcceptingMembershipRepository : IProjectMembershipRepository
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(string, Guid), ScadaLattice.Domain.AccessControl.RoleType> _roles = new();

    public Task<ScadaLattice.Domain.AccessControl.RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_roles.TryGetValue((userId, projectId), out var role) ? role : (ScadaLattice.Domain.AccessControl.RoleType?)null);

    public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> AssignRoleAsync(ScadaLattice.Domain.AccessControl.ProjectMembership membership, CancellationToken cancellationToken = default)
    {
        _roles[(membership.UserId, membership.ProjectId)] = membership.Role;
        return Task.FromResult(true);
    }

    public Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default)
    {
        _roles.TryRemove((userId, projectId), out _);
        return Task.CompletedTask;
    }
}
