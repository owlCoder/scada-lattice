using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.OpenApi.Models;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Events;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Adapters.Rest.Simulators;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.Telemetry;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Application.Audit;
using ScadaLattice.Adapters.Audit;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScadaAuthentication(builder.Configuration, builder.Environment);
builder.Services.AddScoped<ProjectMembershipService>();
builder.Services.AddScoped<GetProjectAccessHandler>();
builder.Services.AddScoped<ICorrelationContext, HttpCorrelationContext>();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddProblemDetails();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
builder.Services.AddScoped<CreateProjectHandler>();
builder.Services.AddScoped<CopyProjectHandler>();
builder.Services.AddScoped<GetProjectHandler>();
builder.Services.AddScoped<ListProjectsHandler>();
builder.Services.AddScoped<ProjectTransferService>();
builder.Services.AddScoped<IProjectConfigurationCopyPort, ProjectConfigurationCopyService>();
builder.Services.AddScoped<ExportProjectHandler>();
builder.Services.AddScoped<ImportProjectHandler>();
builder.Services.AddScoped<SearchAuditEventsHandler>();
// SC-09: Audit:Storage (InMemory or Postgres) chooses the audit store, with the same defaults as Projects:Storage.
builder.Services.AddAuditStorage(builder.Configuration, builder.Environment);

var projectStorage = builder.Configuration["Projects:Storage"]
    ?? (builder.Environment.IsDevelopment() ? "InMemory" : "Postgres");
if (string.Equals(projectStorage, "InMemory", StringComparison.OrdinalIgnoreCase))
{
    if (!builder.Environment.IsDevelopment())
    {
        throw new InvalidOperationException("InMemory project storage is supported only in Development.");
    }

    builder.Services.AddInMemoryProjectRepository();
    builder.Services.AddSingleton<IProjectIdempotencyPort, InMemoryProjectIdempotencyPort>();
    // SC-02 has an in-memory store only, so it is wired with the SC-04 tags next to the in-memory project store.
    // With PostgreSQL project storage the simulator operations are not available yet.
    builder.Services.AddInMemoryTagRegistry();
    builder.Services.AddInMemorySimulatorRegistry();
    builder.Services.AddSimulatorApi();
    // Project export, import and copy carry instances first and their tags second.
    builder.Services.AddInstancesConfigSection();
    builder.Services.AddTagsConfigSection();
    // SC-04: telemetry intake, then history and current value of every accepted reading, and the stale check.
    builder.Services.AddTelemetryIntake();
    builder.Services.AddInMemoryCurrentTagValues();
    builder.Services.Configure<StaleTagOptions>(builder.Configuration.GetSection("TagQuality"));
    builder.Services.AddScoped<GetCurrentTagsHandler>();
    builder.Services.AddSingleton<ICredentialStore, InMemoryCredentialStore>();
}
else if (string.Equals(projectStorage, "Postgres", StringComparison.OrdinalIgnoreCase))
{
    var connectionString = builder.Configuration.GetConnectionString("Projects")
        ?? builder.Configuration["SCADALATTICE_PROJECTS_CONNECTION"];
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException(
            "Postgres project storage requires ConnectionStrings:Projects or SCADALATTICE_PROJECTS_CONNECTION.");
    }

    builder.Services.AddPostgresProjectRepository(connectionString);
    // SC-04: tags share the connection and the transaction of the project.
    builder.Services.AddPostgresTagRegistry();
    builder.Services.AddScoped<IProjectIdempotencyPort, PostgresProjectIdempotencyPort>();
    builder.Services.AddScoped<ICredentialStore, PostgresCredentialStore>();
}
else
{
    throw new InvalidOperationException("Projects:Storage must be InMemory or Postgres.");
}

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();

    // TryAdd: the SC-09 adapter, when registered earlier, is kept.
    builder.Services.TryAddSingleton<IAccessControlAuditPort, DevelopmentAccessControlAuditPort>();
}

// SC-12: permission policies, sign-in fallback and the real project authorization (after the stubs above).
builder.Services.AddScadaAuthorization();

// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "SCADALattice SC-01 project API",
        Version = "1.0.0",
        Description = "Create, read, list and copy projects. Access is checked on the server. "
            + "Project names are trimmed and validated as 3-100 Unicode scalar values without control characters. "
            + "Names are case-sensitive and unique per owner. Owner and actor come from the authenticated context."
    });
    options.OperationFilter<ProjectOpenApiOperationFilter>();
    options.OperationFilter<EventsOpenApiOperationFilter>();
});

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseExceptionHandler();
app.UseStatusCodePages(ApiStatusCodePages.HandleAsync);

if (app.Environment.IsDevelopment())
{
    if (app.Configuration.GetValue<bool>("Rbac:SeedDemoData"))
    {
        await ProjectAccessDemoSeed.SeedAsync(app.Services);

        // The demo password comes from the environment (Auth__DemoPassword), never from the repository.
        var demoPassword = app.Configuration["Auth:DemoPassword"];
        if (string.IsNullOrWhiteSpace(demoPassword))
        {
            app.Logger.LogWarning("Auth:DemoPassword is not set. Demo accounts have no password and cannot log in.");
        }
        else
        {
            await DevelopmentCredentialSeed.SeedAsync(app.Services, demoPassword);
        }
    }

    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

/// <summary>Lets tests start the real application with WebApplicationFactory.</summary>
public partial class Program;
