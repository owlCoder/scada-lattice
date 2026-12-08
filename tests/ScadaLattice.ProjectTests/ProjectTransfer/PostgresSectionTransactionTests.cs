using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.ProjectTests.Repository;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

/// <summary>
/// A section with its own DbContext joins the project transaction through <see cref="ProjectDbTransactionAccessor"/>.
/// </summary>
public sealed class PostgresSectionTransactionTests(PostgresDatabase database)
    : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await using var context = database.CreateContext();
        await context.Database.ExecuteSqlRawAsync(
            "CREATE TABLE IF NOT EXISTS test_section_rows (id uuid PRIMARY KEY, project_id uuid NOT NULL, label text NOT NULL)");
        await context.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE test_section_rows, project_idempotency, project_config_versions, projects CASCADE");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Imported_project_sections_and_receipt_are_committed_together()
    {
        await using var context = database.CreateContext();
        var handler = CreateHandler(context, failLastSection: false);

        var result = await handler.HandleAsync(new ImportProjectCommand(File(), IdempotencyKey: "import-1"));

        await using var fresh = database.CreateContext();
        Assert.Equal(1, await fresh.Projects.CountAsync());
        Assert.Equal(1, await fresh.ProjectIdempotencyRecords.CountAsync());
        var rows = await RowsAsync(fresh);
        var row = Assert.Single(rows);
        Assert.Equal(result.ProjectId, row.ProjectId);
        Assert.Equal("Pumpa", row.Label);
    }

    [Fact]
    public async Task A_failure_in_the_last_section_leaves_no_project_section_rows_or_receipt()
    {
        await using var context = database.CreateContext();
        var handler = CreateHandler(context, failLastSection: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new ImportProjectCommand(File(), IdempotencyKey: "import-1")));

        await using var fresh = database.CreateContext();
        Assert.Equal(0, await fresh.Projects.CountAsync());
        Assert.Equal(0, await fresh.ProjectIdempotencyRecords.CountAsync());
        Assert.Empty(await RowsAsync(fresh));
    }

    [Fact]
    public async Task Accessor_exposes_no_transaction_outside_a_unit_of_work()
    {
        await using var context = database.CreateContext();
        var accessor = new ProjectDbTransactionAccessor(context);

        Assert.Null(accessor.CurrentTransaction);
        await new PostgresUnitOfWork(context).ExecuteAsync(_ =>
        {
            Assert.NotNull(accessor.CurrentTransaction);
            Assert.Same(accessor.Connection, accessor.CurrentTransaction!.Connection);
            return Task.CompletedTask;
        });
        Assert.Null(accessor.CurrentTransaction);
    }

    private static ImportProjectHandler CreateHandler(ProjectDbContext context, bool failLastSection)
    {
        var accessor = new ProjectDbTransactionAccessor(context);
        var sections = new IProjectConfigSection[] { new SqlRowsSection(accessor), new FailingSection(failLastSection) };
        return new ImportProjectHandler(
            new PostgresProjectRepository(context),
            new UserStub(),
            new DevelopmentProjectAuthorizationPort(),
            new DevelopmentProjectAuditPort(),
            new CorrelationStub(),
            TimeProvider.System,
            new PostgresProjectIdempotencyPort(context, new PostgresUnitOfWork(context), TimeProvider.System),
            new AcceptingMembershipRepository(),
            new ProjectTransferService(sections, TimeProvider.System));
    }

    private static async Task<List<SectionRow>> RowsAsync(ProjectDbContext context)
    {
        await using var rows = new SectionDbContext(new DbContextOptionsBuilder<SectionDbContext>()
            .UseNpgsql(context.Database.GetDbConnection()).Options);
        return await rows.Rows.AsNoTracking().ToListAsync();
    }

    private static byte[] File()
    {
        var sourceId = Guid.NewGuid();
        var json = new JsonObject
        {
            ["format"] = "scadalattice-project",
            ["schemaVersion"] = "1.0",
            ["exportedAt"] = "2026-12-01T12:00:00Z",
            ["source"] = new JsonObject { ["projectId"] = sourceId.ToString(), ["name"] = "Postrojenje A", ["configVersion"] = 1 },
            ["sections"] = new JsonArray
            {
                new JsonObject
                {
                    ["name"] = "rows",
                    ["version"] = "1.0",
                    ["data"] = new JsonObject
                    {
                        ["rows"] = new JsonArray { new JsonObject { ["id"] = Guid.NewGuid().ToString(), ["label"] = "Pumpa" } }
                    }
                },
                new JsonObject { ["name"] = "last", ["version"] = "1.0", ["data"] = new JsonObject() }
            }
        };
        return ExportFiles.Signed(json);
    }

    private sealed class SqlRowsSection(ProjectDbTransactionAccessor accessor) : IProjectConfigSection
    {
        public string Name => "rows";

        public string Version => "1.0";

        public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public SectionManifest Describe(JsonElement data) => new(
            data.GetProperty("rows").EnumerateArray()
                .Select(row => new ConfigReference("row", row.GetProperty("id").GetString()!)).ToList(),
            Array.Empty<ConfigReference>(),
            Array.Empty<Guid>(),
            Array.Empty<SectionIssue>());

        public async Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap,
            CancellationToken cancellationToken = default)
        {
            var transaction = accessor.CurrentTransaction
                ?? throw new InvalidOperationException("Sections must run inside the caller's transaction.");
            await using var context = new SectionDbContext(new DbContextOptionsBuilder<SectionDbContext>()
                .UseNpgsql(accessor.Connection).Options);
            await context.Database.UseTransactionAsync(transaction, cancellationToken);

            foreach (var row in data.GetProperty("rows").EnumerateArray())
            {
                context.Rows.Add(new SectionRow
                {
                    Id = idMap.Map("row", row.GetProperty("id").GetGuid()),
                    ProjectId = destinationProjectId,
                    Label = row.GetProperty("label").GetString()!
                });
            }

            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class FailingSection(bool fail) : IProjectConfigSection
    {
        public string Name => "last";

        public string Version => "1.0";

        public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public SectionManifest Describe(JsonElement data) => new(
            Array.Empty<ConfigReference>(), Array.Empty<ConfigReference>(), Array.Empty<Guid>(), Array.Empty<SectionIssue>());

        public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap,
            CancellationToken cancellationToken = default) =>
            fail ? Task.FromException(new InvalidOperationException("Last section failed.")) : Task.CompletedTask;
    }

    private sealed class SectionDbContext(DbContextOptions<SectionDbContext> options) : DbContext(options)
    {
        public DbSet<SectionRow> Rows => Set<SectionRow>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<SectionRow>(row =>
            {
                row.ToTable("test_section_rows");
                row.HasKey(item => item.Id);
                row.Property(item => item.Id).HasColumnName("id");
                row.Property(item => item.ProjectId).HasColumnName("project_id");
                row.Property(item => item.Label).HasColumnName("label");
            });
        }
    }

    private sealed class SectionRow
    {
        public Guid Id { get; set; }

        public Guid ProjectId { get; set; }

        public string Label { get; set; } = string.Empty;
    }

    private sealed class UserStub : ICurrentUser
    {
        public string UserId => "importer-1";
    }

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "import-request-1";
    }
}
