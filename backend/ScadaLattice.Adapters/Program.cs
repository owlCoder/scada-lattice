using Microsoft.OpenApi.Models;
using ScadaLattice.Adapters.Rest.Authentication;
using ScadaLattice.Adapters.Rest.Correlation;
using ScadaLattice.Adapters.Rest.Datasets;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.Events;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Adapters.Rest.Simulators;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Application.Audit;
using ScadaLattice.Adapters.Audit;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
builder.Services.ConfigureOptions<ConfigureApiBehaviorOptions>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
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
    // SC-02 and SC-04 have in-memory stores only, so they are wired next to the in-memory project store.
    // With PostgreSQL project storage the simulator operations are not available yet.
    builder.Services.AddInMemoryTagRegistry();
    builder.Services.AddInMemorySimulatorRegistry();
    builder.Services.AddSimulatorApi();
    // Project export, import and copy carry instances first and their tags second.
    builder.Services.AddInstancesConfigSection();
    builder.Services.AddTagsConfigSection();
    // SC-11: datasets and their tags live in memory too, so dataset import and replay are wired here.
    // Datasets:StorageRoot is the folder for the imported CSV files.
    var datasetStorageRoot = builder.Configuration["Datasets:StorageRoot"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "data", "datasets");
    builder.Services.AddDatasetApi(datasetStorageRoot);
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
    builder.Services.AddScoped<IProjectIdempotencyPort, PostgresProjectIdempotencyPort>();
}
else
{
    throw new InvalidOperationException("Projects:Storage must be InMemory or Postgres.");
}

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSingleton<IProjectAuthorizationPort, DevelopmentProjectAuthorizationPort>();
}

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
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();
