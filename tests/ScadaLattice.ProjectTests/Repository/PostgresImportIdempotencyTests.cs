using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class PostgresImportIdempotencyTests(PostgresDatabase database)
    : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private const string UserId = "importer-1";
    private const string Key = "import-request-1";
    private static readonly string Fingerprint = Hash("import-file-one");

    public async Task InitializeAsync()
    {
        await using var context = database.CreateContext();
        await context.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE project_idempotency, project_config_versions, projects CASCADE");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Import_result_is_stored_under_its_own_contract_and_replayed_from_a_fresh_context()
    {
        ImportProjectResult first;
        await using (var context = database.CreateContext())
        {
            first = await ExecuteAsync(context, Fingerprint, token => ImportAsync(context, token));
        }

        await using var fresh = database.CreateContext();
        var replay = await ExecuteAsync(fresh, Fingerprint, _ =>
            throw new InvalidOperationException("A persisted result must not execute again."));

        Assert.Equal(first, replay);
        Assert.Equal(1, await fresh.Projects.CountAsync());
        var receipt = await fresh.ProjectIdempotencyRecords.SingleAsync();
        Assert.Equal("IMPORT", receipt.Action);
        Assert.Equal("sc01.import-result/1", receipt.ResultContract);
        var project = await new PostgresProjectRepository(fresh).GetAsync(first.ProjectId);
        Assert.Equal(ProjectConfigChangeReason.Imported, Assert.Single(project!.Versions).Reason);
    }

    [Fact]
    public async Task Reusing_an_import_key_with_another_file_conflicts_without_executing()
    {
        await using (var context = database.CreateContext())
        {
            await ExecuteAsync(context, Fingerprint, token => ImportAsync(context, token));
        }

        await using var fresh = database.CreateContext();
        await Assert.ThrowsAsync<IdempotencyConflictException>(() => ExecuteAsync(fresh, Hash("import-file-two"), _ =>
            throw new InvalidOperationException("A conflicting request must not execute.")));

        Assert.Equal(1, await fresh.Projects.CountAsync());
    }

    [Fact]
    public async Task A_failed_import_leaves_neither_the_project_nor_a_receipt()
    {
        await using var context = database.CreateContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteAsync(context, Fingerprint, async token =>
        {
            await ImportAsync(context, token);
            throw new InvalidOperationException("A section failed.");
        }));

        await using var fresh = database.CreateContext();
        Assert.Equal(0, await fresh.Projects.CountAsync());
        Assert.Equal(0, await fresh.ProjectIdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Import_and_create_keys_have_independent_scopes()
    {
        await using var context = database.CreateContext();
        var port = new PostgresProjectIdempotencyPort(context, new PostgresUnitOfWork(context), TimeProvider.System);

        await ExecuteAsync(context, Fingerprint, token => ImportAsync(context, token));
        var created = await port.ExecuteAsync(UserId, ProjectAction.Create, Key, Fingerprint, async token =>
        {
            var project = ScadaProject.Create(Guid.NewGuid(), "Kreiran projekat", UserId, UserId,
                DateTimeOffset.UtcNow, ProjectConfigChangeReason.Created);
            await new PostgresProjectRepository(context).SaveAsync(project, ProjectConfigVersions.NotStored, token);
            return new CreateProjectResult(project.Id, project.ConfigVersion);
        });

        Assert.NotEqual(Guid.Empty, created.ProjectId);
        Assert.Equal(2, await context.ProjectIdempotencyRecords.CountAsync());
    }

    private static Task<ImportProjectResult> ExecuteAsync(
        ProjectDbContext context,
        string fingerprint,
        Func<CancellationToken, Task<ImportProjectResult>> operation)
    {
        var port = new PostgresProjectIdempotencyPort(context, new PostgresUnitOfWork(context), TimeProvider.System);
        return port.ExecuteAsync(UserId, ProjectAction.Import, Key, fingerprint, operation);
    }

    private static async Task<ImportProjectResult> ImportAsync(ProjectDbContext context, CancellationToken token)
    {
        var project = ScadaProject.Create(Guid.NewGuid(), "Uvezeni projekat", UserId, UserId,
            DateTimeOffset.UtcNow, ProjectConfigChangeReason.Imported);
        await new PostgresProjectRepository(context).SaveAsync(project, ProjectConfigVersions.NotStored, token);
        return new ImportProjectResult(project.Id, project.ConfigVersion);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
