using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.CommandTests.Infrastructure;

/// <summary>
/// Behaviour every <see cref="ICommandExecutionRepository"/> must have. A replacement implementation, such as a
/// PostgreSQL one, inherits these tests and must pass them unchanged (ARH-03).
/// </summary>
public abstract class CommandExecutionRepositoryContract
{
    protected static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    protected static readonly Guid OtherProjectId = Guid.Parse("99999999-9999-9999-9999-999999999999");
    protected static readonly Guid I1 = Guid.Parse("22222222-2222-2222-2222-222222222221");
    protected static readonly Guid I2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset Start = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    protected abstract ICommandExecutionRepository CreateRepository();

    [Fact]
    public async Task AddedExecution_CanBeReadBack_WithItsWholeOutcome()
    {
        var repository = CreateRepository();
        var execution = Succeeded(I1, Start, resultingVersion: 4);

        await repository.AddAsync(execution);
        var stored = await repository.GetAsync(ProjectId, I1, execution.Id);

        Assert.NotNull(stored);
        Assert.Equal(execution.Id, stored.Id);
        Assert.Equal(CommandStatus.Succeeded, stored.Status);
        Assert.Equal(4, stored.ResultingStateVersion);
        Assert.Equal("corr-1", stored.CorrelationId);
        Assert.Equal("operator-1", stored.ActorId);
        Assert.Equal(TagValue.Boolean(true), stored.Args["enabled"]);
    }

    [Fact]
    public async Task RejectedExecution_KeepsItsReason()
    {
        var repository = CreateRepository();
        var execution = Rejected(I1, Start, "INTERLOCK_ACTIVE");

        await repository.AddAsync(execution);
        var stored = await repository.GetAsync(ProjectId, I1, execution.Id);

        Assert.Equal((CommandStatus.Rejected, "INTERLOCK_ACTIVE"), (stored!.Status, stored.ReasonCode));
        Assert.Null(stored.ResultingStateVersion);
    }

    [Fact]
    public async Task ExecutionOfAnotherProjectOrInstance_BehavesAsIfItDidNotExist()
    {
        var repository = CreateRepository();
        var execution = Succeeded(I1, Start);
        await repository.AddAsync(execution);

        Assert.Null(await repository.GetAsync(OtherProjectId, I1, execution.Id));
        Assert.Null(await repository.GetAsync(ProjectId, I2, execution.Id));
        Assert.Null(await repository.GetAsync(ProjectId, I1, Guid.NewGuid()));
    }

    [Fact]
    public async Task UncompletedExecution_IsRefused_AndNothingIsWritten()
    {
        var repository = CreateRepository();
        var execution = Received(I1, Start);

        await Assert.ThrowsAsync<InvalidCommandExecutionException>(() => repository.AddAsync(execution));

        Assert.Null(await repository.GetAsync(ProjectId, I1, execution.Id));
    }

    [Fact]
    public async Task RepeatedId_IsRefused_AndTheStoredExecutionIsKept()
    {
        var repository = CreateRepository();
        var id = Guid.NewGuid();
        await repository.AddAsync(Succeeded(I1, Start, id: id));

        var error = await Assert.ThrowsAsync<DuplicateCommandExecutionException>(() =>
            repository.AddAsync(Rejected(I1, Start, "STATE_CONFLICT", id: id)));

        Assert.Equal(id, error.ExecutionId);
        Assert.Equal(CommandStatus.Succeeded, (await repository.GetAsync(ProjectId, I1, id))!.Status);
    }

    [Fact]
    public async Task List_IsNewestFirst_OnlyForTheInstance_WithTheTotal()
    {
        var repository = CreateRepository();
        var oldest = Succeeded(I1, Start);
        var middle = Rejected(I1, Start.AddSeconds(1), "STATE_VERSION_CONFLICT");
        var newest = Succeeded(I1, Start.AddSeconds(2));
        await repository.AddAsync(middle);
        await repository.AddAsync(newest);
        await repository.AddAsync(oldest);
        await repository.AddAsync(Succeeded(I2, Start.AddSeconds(3)));

        var page = await repository.ListAsync(ProjectId, I1, page: 1, pageSize: 50);

        Assert.Equal(new[] { newest.Id, middle.Id, oldest.Id }, page.Items.Select(item => item.Id));
        Assert.Equal((1, 50, 3), (page.Page, page.PageSize, page.TotalCount));
    }

    [Fact]
    public async Task List_WithTheSameTime_IsOrderedById()
    {
        var repository = CreateRepository();
        var first = Succeeded(I1, Start, id: Guid.Parse("00000000-0000-0000-0000-000000000001"));
        var second = Succeeded(I1, Start, id: Guid.Parse("00000000-0000-0000-0000-000000000002"));
        await repository.AddAsync(second);
        await repository.AddAsync(first);

        var page = await repository.ListAsync(ProjectId, I1, 1, 50);

        Assert.Equal(new[] { first.Id, second.Id }, page.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task List_IsPaged()
    {
        var repository = CreateRepository();
        for (var second = 0; second < 5; second++)
        {
            await repository.AddAsync(Succeeded(I1, Start.AddSeconds(second)));
        }

        var page2 = await repository.ListAsync(ProjectId, I1, page: 2, pageSize: 2);
        var page3 = await repository.ListAsync(ProjectId, I1, page: 3, pageSize: 2);
        var beyond = await repository.ListAsync(ProjectId, I1, page: int.MaxValue, pageSize: 200);

        Assert.Equal(new[] { Start.AddSeconds(2), Start.AddSeconds(1) }, page2.Items.Select(item => item.ReceivedAt));
        Assert.Equal(new[] { Start }, page3.Items.Select(item => item.ReceivedAt));
        Assert.Empty(beyond.Items);
        Assert.All(new[] { page2, page3, beyond }, page => Assert.Equal(5, page.TotalCount));
    }

    [Fact]
    public async Task EmptyHistory_IsAnEmptyPage()
    {
        var page = await CreateRepository().ListAsync(ProjectId, I1, 1, 50);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.TotalCount);
    }

    [Theory]
    [InlineData(0, 50, "page")]
    [InlineData(1, 0, "pageSize")]
    [InlineData(1, 201, "pageSize")]
    public async Task InvalidPage_IsRefused(int page, int pageSize, string field)
    {
        var error = await Assert.ThrowsAsync<InvalidCommandQueryException>(() =>
            CreateRepository().ListAsync(ProjectId, I1, page, pageSize));

        Assert.Equal(field, error.Field);
    }

    [Fact]
    public async Task EmptyIdentifiers_AreRefused_WithTheArgumentName()
    {
        var repository = CreateRepository();

        Assert.Equal("projectId", (await Assert.ThrowsAsync<InvalidCommandQueryException>(() =>
            repository.GetAsync(Guid.Empty, I1, Guid.NewGuid()))).Field);
        Assert.Equal("instanceId", (await Assert.ThrowsAsync<InvalidCommandQueryException>(() =>
            repository.ListAsync(ProjectId, Guid.Empty, 1, 50))).Field);
        Assert.Equal("executionId", (await Assert.ThrowsAsync<InvalidCommandQueryException>(() =>
            repository.GetAsync(ProjectId, I1, Guid.Empty))).Field);
    }

    private static CommandExecution Received(Guid instanceId, DateTimeOffset receivedAt, Guid? id = null) =>
        CommandExecution.Receive(
            id ?? Guid.NewGuid(),
            ProjectId,
            instanceId,
            "set_pump",
            new Dictionary<string, TagValue> { ["enabled"] = TagValue.Boolean(true) },
            "operator-1",
            "key-1",
            expectedStateVersion: 3,
            "corr-1",
            receivedAt);

    private static CommandExecution Succeeded(Guid instanceId, DateTimeOffset receivedAt, int resultingVersion = 4, Guid? id = null)
    {
        var execution = Received(instanceId, receivedAt, id);
        execution.MarkValidated();
        execution.Accept();
        execution.StartExecuting();
        execution.Succeed(receivedAt, resultingVersion);
        return execution;
    }

    private static CommandExecution Rejected(Guid instanceId, DateTimeOffset receivedAt, string reasonCode, Guid? id = null)
    {
        var execution = Received(instanceId, receivedAt, id);
        execution.Reject(reasonCode, "The command was not executed.", receivedAt);
        return execution;
    }
}
