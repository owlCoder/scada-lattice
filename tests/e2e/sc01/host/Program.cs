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
