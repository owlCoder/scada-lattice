using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class InMemoryProjectIdempotencyTests
{
    private const string UserId = "owner-1";
    private const string Key = "create-request-1";
    private const string Fingerprint = "request-content-1";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Repeating_a_successful_request_returns_the_original_result_without_another_write()
    {
        var context = new TestContext();
        var calls = 0;
        async Task<CreateProjectResult> Create(CancellationToken token)
        {
            calls++;
            return await context.CreateAsync(token);
        }

        var first = await context.ExecuteAsync(Create);
        var repeated = await context.ExecuteAsync(Create);

        Assert.Equal(first, repeated);
        Assert.Equal(1, calls);
        Assert.Equal(first.ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
    }

    [Fact]
    public async Task Concurrent_matching_requests_share_one_execution_and_one_saved_project()
    {
        var context = new TestContext();
        var blocked = new BlockedCreation(context);
        var first = context.ExecuteAsync(blocked.RunAsync);
        await blocked.Started.Task.WaitAsync(Timeout);

        Task<CreateProjectResult>[] duplicates;
        try
        {
            duplicates = Enumerable.Range(0, 20)
                .Select(_ => context.ExecuteAsync(blocked.RunAsync))
                .ToArray();
            Assert.All(duplicates, task => Assert.False(task.IsCompleted));
        }
        finally
        {
            blocked.Release.TrySetResult(true);
        }

        var results = await Task.WhenAll(duplicates.Prepend(first)).WaitAsync(Timeout);

        Assert.Equal(1, blocked.Calls);
        Assert.All(results, result => Assert.Equal(results[0], result));
        Assert.Equal(results[0].ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
    }

    [Fact]
    public async Task Changed_content_conflicts_during_execution_and_after_completion_without_invoking_it()
    {
        var context = new TestContext();
        var blocked = new BlockedCreation(context);
        var first = context.ExecuteAsync(blocked.RunAsync);
        await blocked.Started.Task.WaitAsync(Timeout);
        var conflictingCalls = 0;
        Task<CreateProjectResult> ConflictingOperation(CancellationToken token)
        {
            conflictingCalls++;
            return context.CreateAsync(token, name: "Drugi projekat");
        }

        try
        {
            await Assert.ThrowsAsync<IdempotencyConflictException>(() => context.Port.ExecuteAsync(
                UserId, ProjectAction.Create, Key, "different-content", ConflictingOperation));
        }
        finally
        {
            blocked.Release.TrySetResult(true);
        }

        var result = await first.WaitAsync(Timeout);
        await Assert.ThrowsAsync<IdempotencyConflictException>(() => context.Port.ExecuteAsync(
            UserId, ProjectAction.Create, Key, "different-content", ConflictingOperation));

        Assert.Equal(0, conflictingCalls);
        Assert.Equal(result.ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
    }

    [Fact]
    public async Task The_same_key_is_independent_for_different_users_and_actions()
    {
        var context = new TestContext();

        var first = await context.ExecuteAsync(token => context.CreateAsync(token, name: "Prvi projekat"));
        var otherUser = await context.Port.ExecuteAsync(
            "owner-2", ProjectAction.Create, Key, Fingerprint,
            token => context.CreateAsync(token, name: "Prvi projekat", ownerId: "owner-2"));
        var otherAction = await context.Port.ExecuteAsync(
            UserId, ProjectAction.Copy, Key, Fingerprint,
            token => context.CreateAsync(token, name: "Kopija projekta", origin: ProjectConfigChangeReason.Copied));

        Assert.Equal(3, new[] { first.ProjectId, otherUser.ProjectId, otherAction.ProjectId }.Distinct().Count());
        Assert.Equal(3, (await context.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task Failure_rolls_back_inserts_and_version_changes_and_allows_a_successful_retry()
    {
        var context = new TestContext();
        var existing = ProjectExamples.Create(name: "Postojeci projekat");
        await context.Repository.SaveAsync(existing, ProjectConfigVersions.NotStored);
        var inserted = ProjectExamples.Create(name: "Nedovrsen projekat");
        var failure = new InvalidOperationException("Failure after saving project data.");

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => context.ExecuteAsync(async token =>
        {
            var loaded = (await context.Repository.GetAsync(existing.Id, token))!;
            loaded.RecordConfigurationChange(1, UserId, ProjectExamples.CreatedAt.AddMinutes(1));
            await context.Repository.SaveAsync(loaded, 1, token);
            await context.Repository.SaveAsync(inserted, ProjectConfigVersions.NotStored, token);
            throw failure;
        }));

        Assert.Same(failure, actual);
        Assert.Null(await context.Repository.GetAsync(inserted.Id));
        var unchanged = await context.Repository.GetAsync(existing.Id);
        Assert.NotNull(unchanged);
        Assert.Equal(1, unchanged.ConfigVersion);
        Assert.Single(unchanged.Versions);

        var retry = await context.ExecuteAsync(token => context.CreateAsync(token));
        var repeated = await context.ExecuteAsync(_ =>
            throw new InvalidOperationException("A completed retry must not execute again."));

        Assert.Equal(retry, repeated);
        Assert.Equal(2, (await context.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task Cancelling_a_waiting_duplicate_does_not_cancel_the_original_execution()
    {
        var context = new TestContext();
        var blocked = new BlockedCreation(context);
        var first = context.ExecuteAsync(blocked.RunAsync);
        await blocked.Started.Task.WaitAsync(Timeout);
        using var cancellation = new CancellationTokenSource();

        try
        {
            var duplicate = context.ExecuteAsync(blocked.RunAsync, cancellation.Token);
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => duplicate.WaitAsync(Timeout));
            Assert.False(first.IsCompleted);
        }
        finally
        {
            blocked.Release.TrySetResult(true);
        }

        var result = await first.WaitAsync(Timeout);
        var replay = await context.ExecuteAsync(blocked.RunAsync);

        Assert.Equal(result, replay);
        Assert.Equal(1, blocked.Calls);
        Assert.Single(await context.Repository.ListAsync());
    }

    [Fact]
    public async Task Cancelled_execution_rolls_back_its_write_and_allows_retrying_the_key()
    {
        var context = new TestContext();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => context.ExecuteAsync(async token =>
        {
            var result = await context.CreateAsync(token);
            cancellation.Cancel();
            token.ThrowIfCancellationRequested();
            return result;
        }, cancellation.Token));

        Assert.Empty(await context.Repository.ListAsync());
        var retry = await context.ExecuteAsync(token => context.CreateAsync(token));
        Assert.Equal(retry.ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
    }

    private sealed class TestContext
    {
        public InMemoryProjectRepository Repository { get; }
        public InMemoryProjectIdempotencyPort Port { get; }

        public TestContext()
        {
            var store = new InMemoryProjectStore();
            Repository = new InMemoryProjectRepository(store);
            Port = new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store));
        }

        public Task<CreateProjectResult> ExecuteAsync(
            Func<CancellationToken, Task<CreateProjectResult>> operation,
            CancellationToken cancellationToken = default) =>
            Port.ExecuteAsync(UserId, ProjectAction.Create, Key, Fingerprint, operation, cancellationToken);

        public async Task<CreateProjectResult> CreateAsync(
            CancellationToken token,
            string name = "Postrojenje A",
            string ownerId = UserId,
            ProjectConfigChangeReason origin = ProjectConfigChangeReason.Created)
        {
            var project = ProjectExamples.Create(name: name, ownerId: ownerId, origin: origin);
            await Repository.SaveAsync(project, ProjectConfigVersions.NotStored, token);
            return new CreateProjectResult(project.Id, project.ConfigVersion);
        }
    }

    private sealed class BlockedCreation(TestContext context)
    {
        public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<bool> Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Calls { get; private set; }

        public async Task<CreateProjectResult> RunAsync(CancellationToken token)
        {
            Calls++;
            Started.TrySetResult(true);
            await Release.Task.WaitAsync(Timeout, token);
            return await context.CreateAsync(token);
        }
    }
}
