using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class PostgresProjectIdempotencyTests(PostgresDatabase database)
    : IClassFixture<PostgresDatabase>, IAsyncLifetime
{
    private const string UserId = "owner-1";
    private const string Key = "durable-request-1";
    private static readonly string Fingerprint = Hash("request-one");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task InitializeAsync()
    {
        await using var context = database.CreateContext();
        // The fixture owns an isolated Testcontainers database, never the application's database.
        await context.Database.ExecuteSqlRawAsync(
            "TRUNCATE TABLE project_idempotency, project_config_versions, projects CASCADE");
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Fresh_context_replays_the_saved_result_even_after_the_project_version_changes()
    {
        CreateProjectResult first;
        await using (var context = database.CreateContext())
        {
            first = await ExecuteAsync(context, token => CreateAsync(context, token));
            var repository = new PostgresProjectRepository(context);
            var project = (await repository.GetAsync(first.ProjectId))!;
            project.RecordConfigurationChange(1, UserId, project.UpdatedAt.AddMinutes(1));
            await repository.SaveAsync(project, 1);
        }

        await using var fresh = database.CreateContext();
        var replay = await ExecuteAsync(fresh, _ =>
            throw new InvalidOperationException("A persisted result must not execute again."));

        Assert.Equal(first, replay);
        Assert.Equal(1, replay.ConfigVersion);
        Assert.Equal(2, (await new PostgresProjectRepository(fresh).GetAsync(first.ProjectId))!.ConfigVersion);
        Assert.Equal(1, await fresh.Projects.CountAsync());
        var receipt = await fresh.ProjectIdempotencyRecords.SingleAsync();
        Assert.Equal("sc01.create-result/1", receipt.ResultContract);
        Assert.Equal(TimeSpan.Zero, receipt.CompletedAt.Offset);
    }

    [Fact]
    public async Task Concurrent_connections_wait_for_the_same_lock_and_create_one_project()
    {
        await using var firstContext = database.CreateContext();
        await using var secondContext = database.CreateContext();
        var entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var first = ExecuteAsync(firstContext, async token =>
        {
            Interlocked.Increment(ref calls);
            var result = await CreateAsync(firstContext, token);
            entered.TrySetResult(true);
            await release.Task.WaitAsync(Timeout, token);
            return result;
        });
        Task<CreateProjectResult>? second = null;
        try
        {
            await entered.Task.WaitAsync(Timeout);
            second = ExecuteAsync(secondContext, async token =>
            {
                Interlocked.Increment(ref calls);
                return await CreateAsync(secondContext, token);
            });
            await WaitForBlockedAdvisoryLockAsync();
            Assert.False(second.IsCompleted);
        }
        finally
        {
            release.TrySetResult(true);
            await first.WaitAsync(Timeout);
        }

        var replay = await second!.WaitAsync(Timeout);
        Assert.Equal(await first, replay);
        Assert.Equal(1, calls);
        await using var verification = database.CreateContext();
        Assert.Equal(1, await verification.Projects.CountAsync());
        Assert.Equal(1, await verification.ProjectIdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Different_content_for_a_saved_key_conflicts_without_executing_the_callback()
    {
        await using (var first = database.CreateContext())
        {
            await ExecuteAsync(first, token => CreateAsync(first, token));
        }
        await using var fresh = database.CreateContext();
        var calls = 0;

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => ExecuteAsync(fresh, token =>
        {
            calls++;
            return CreateAsync(fresh, token, name: "Drugi projekat");
        }, fingerprint: Hash("different-content")));

        Assert.Equal(0, calls);
        Assert.Equal(1, await fresh.Projects.CountAsync());
        Assert.Equal(1, await fresh.ProjectIdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Failure_after_project_write_rolls_back_both_project_and_receipt_and_allows_retry()
    {
        var failure = new InvalidOperationException("Failure after project insertion.");
        await using (var context = database.CreateContext())
        {
            var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => ExecuteAsync(context, async token =>
            {
                await CreateAsync(context, token);
                throw failure;
            }));
            Assert.Same(failure, actual);
        }

        await using var fresh = database.CreateContext();
        Assert.Equal(0, await fresh.Projects.CountAsync());
        Assert.Equal(0, await fresh.ProjectConfigVersions.CountAsync());
        Assert.Equal(0, await fresh.ProjectIdempotencyRecords.CountAsync());
        var retry = await ExecuteAsync(fresh, token => CreateAsync(fresh, token));
        Assert.NotEqual(Guid.Empty, retry.ProjectId);
        Assert.Equal(1, await fresh.Projects.CountAsync());
        Assert.Equal(1, await fresh.ProjectIdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Cancellation_rolls_back_the_write_and_releases_the_key_for_retry()
    {
        using var cancellation = new CancellationTokenSource();
        await using (var context = database.CreateContext())
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExecuteAsync(context, async token =>
            {
                var result = await CreateAsync(context, token);
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
                return result;
            }, cancellationToken: cancellation.Token));
        }

        await using var fresh = database.CreateContext();
        Assert.Equal(0, await fresh.Projects.CountAsync());
        Assert.Equal(0, await fresh.ProjectIdempotencyRecords.CountAsync());
        await ExecuteAsync(fresh, token => CreateAsync(fresh, token)).WaitAsync(Timeout);
        Assert.Equal(1, await fresh.Projects.CountAsync());
        Assert.Equal(1, await fresh.ProjectIdempotencyRecords.CountAsync());
    }

    [Fact]
    public async Task Users_actions_and_key_casing_have_independent_scopes()
    {
        await using var context = database.CreateContext();
        var first = await ExecuteAsync(context, token => CreateAsync(context, token));
        var otherUser = await ExecuteAsync(context,
            token => CreateAsync(context, token, ownerId: "owner-2"), userId: "owner-2");
        var otherKey = await ExecuteAsync(context,
            token => CreateAsync(context, token, name: "Drugi kljuc"), key: "Durable-request-1");
        var copy = await Port(context).ExecuteAsync(UserId, ProjectAction.Copy, Key, Fingerprint, async token =>
        {
            var project = ProjectExamples.Create(name: "Kopija", origin: ProjectConfigChangeReason.Copied);
            await new PostgresProjectRepository(context).SaveAsync(project, 0, token);
            return new CopyProjectResult(project.Id, project.ConfigVersion);
        });

        Assert.Equal(4, new[] { first.ProjectId, otherUser.ProjectId, otherKey.ProjectId, copy.ProjectId }.Distinct().Count());
        Assert.Equal(4, await context.Projects.CountAsync());
        Assert.Equal(4, await context.ProjectIdempotencyRecords.CountAsync());
    }

    private async Task WaitForBlockedAdvisoryLockAsync()
    {
        await using var context = database.CreateContext();
        using var timeout = new CancellationTokenSource(Timeout);
        while (true)
        {
            var count = await context.Database.SqlQueryRaw<int>(
                """
                SELECT count(*)::integer AS "Value" FROM pg_locks
                WHERE locktype = 'advisory' AND NOT granted
                  AND database = (SELECT oid FROM pg_database WHERE datname = current_database())
                """).SingleAsync(timeout.Token);
            if (count > 0) return;
            await Task.Delay(25, timeout.Token);
        }
    }

    private static PostgresProjectIdempotencyPort Port(ProjectDbContext context) =>
        new(context, new PostgresUnitOfWork(context), TimeProvider.System);

    private static Task<CreateProjectResult> ExecuteAsync(ProjectDbContext context,
        Func<CancellationToken, Task<CreateProjectResult>> operation,
        string userId = UserId, string key = Key, string? fingerprint = null,
        CancellationToken cancellationToken = default) =>
        Port(context).ExecuteAsync(userId, ProjectAction.Create, key, fingerprint ?? Fingerprint, operation, cancellationToken);

    private static async Task<CreateProjectResult> CreateAsync(ProjectDbContext context, CancellationToken token,
        string name = "Postrojenje A", string ownerId = UserId)
    {
        var project = ProjectExamples.Create(name: name, ownerId: ownerId);
        await new PostgresProjectRepository(context).SaveAsync(project, 0, token);
        return new CreateProjectResult(project.Id, project.ConfigVersion);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
