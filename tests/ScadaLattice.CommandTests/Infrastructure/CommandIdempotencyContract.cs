using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands;

namespace ScadaLattice.CommandTests.Infrastructure;

/// <summary>
/// Behaviour every <see cref="ICommandIdempotencyPort"/> must have (specification 7, SC-S3, AT-SC-06). A replacement
/// implementation inherits these tests and must pass them unchanged (ARH-03).
/// </summary>
public abstract class CommandIdempotencyContract
{
    private static readonly Guid ProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid I1 = Guid.Parse("22222222-2222-2222-2222-222222222221");
    private static readonly Guid I2 = Guid.Parse("22222222-2222-2222-2222-222222222222");

    protected abstract ICommandIdempotencyPort CreatePort();

    [Fact]
    public async Task FirstRequest_Runs_AndTheRepeatGetsTheSavedResultWithoutRunning()
    {
        var port = CreatePort();
        var runs = 0;
        var result = Result(CommandStatus.Succeeded);

        var first = await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, result));
        var second = await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(1, runs);
        Assert.Same(result, first);
        Assert.Same(result, second);
    }

    [Fact]
    public async Task RejectedResult_IsSavedLikeASuccess()
    {
        var port = CreatePort();
        var runs = 0;
        var rejected = Result(CommandStatus.Rejected, "INTERLOCK_ACTIVE");

        await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, rejected));
        var repeat = await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(1, runs);
        Assert.Same(rejected, repeat);
    }

    [Fact]
    public async Task SameKeyWithAnotherFingerprint_IsAConflict_AndRunsNothing()
    {
        var port = CreatePort();
        var runs = 0;
        await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-2", Count(() => runs++, Result(CommandStatus.Succeeded))));

        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData("operator-2", false, "key-1")]
    [InlineData("operator-1", true, "key-1")]
    [InlineData("operator-1", false, "key-2")]
    public async Task KeyIsScopedToUserInstanceAndKey(string userId, bool otherInstance, string key)
    {
        var port = CreatePort();
        var runs = 0;
        await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        await port.ExecuteAsync(userId, ProjectId, otherInstance ? I2 : I1, key, "fp-other", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task KeyIsScopedToTheProject()
    {
        var port = CreatePort();
        var runs = 0;
        await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        await port.ExecuteAsync("operator-1", Guid.NewGuid(), I1, "key-1", "fp-other", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task UserIdIsNormalizedLikeEverywhereElse()
    {
        var port = CreatePort();
        var runs = 0;
        await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        await port.ExecuteAsync("  operator-1  ", ProjectId, I1, "key-1", "fp-1", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(1, runs);
    }

    [Fact]
    public async Task FailedRun_IsNotSaved_SoTheKeyCanBeRetried()
    {
        var port = CreatePort();
        var runs = 0;

        await Assert.ThrowsAsync<DependencyUnavailableException>(() =>
            port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", _ =>
            {
                runs++;
                throw new DependencyUnavailableException();
            }));
        var retry = await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-2", Count(() => runs++, Result(CommandStatus.Succeeded)));

        Assert.Equal(2, runs);
        Assert.True(retry.Succeeded);
    }

    [Fact]
    public async Task CancelledRun_IsNotSaved()
    {
        var port = CreatePort();
        using var cancellation = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", _ =>
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
                return Task.FromResult(Result(CommandStatus.Succeeded));
            }, cancellation.Token));

        var retry = await port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", _ => Task.FromResult(Result(CommandStatus.Succeeded)));
        Assert.True(retry.Succeeded);
    }

    [Fact]
    public async Task ConcurrentMatchingRequests_ShareOneRun()
    {
        var port = CreatePort();
        var runs = 0;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var result = Result(CommandStatus.Succeeded);
        Func<CancellationToken, Task<ExecuteSimulatorCommandResult>> slow = async _ =>
        {
            Interlocked.Increment(ref runs);
            await release.Task;
            return result;
        };

        var first = port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", slow);
        var second = port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", slow);
        release.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, runs);
        Assert.All(results, shared => Assert.Same(result, shared));
    }

    [Fact]
    public async Task ConflictingRequestWhileTheFirstRuns_IsAConflict()
    {
        var port = CreatePort();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", async _ =>
        {
            await release.Task;
            return Result(CommandStatus.Succeeded);
        });

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-2", _ => Task.FromResult(Result(CommandStatus.Succeeded))));

        release.SetResult();
        Assert.True((await first).Succeeded);
    }

    [Fact]
    public async Task CancellingAWaitingDuplicate_DoesNotCancelTheRun()
    {
        var port = CreatePort();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", async _ =>
        {
            await release.Task;
            return Result(CommandStatus.Succeeded);
        });
        using var cancellation = new CancellationTokenSource();
        var waiting = port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", _ => Task.FromResult(Result(CommandStatus.Succeeded)), cancellation.Token);

        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        release.SetResult();

        Assert.True((await first).Succeeded);
    }

    [Fact]
    public async Task InvalidArguments_AreRefused()
    {
        var port = CreatePort();
        Func<CancellationToken, Task<ExecuteSimulatorCommandResult>> operation = _ => Task.FromResult(Result(CommandStatus.Succeeded));

        await Assert.ThrowsAnyAsync<ArgumentException>(() => port.ExecuteAsync("operator-1", ProjectId, I1, " ", "fp-1", operation));
        await Assert.ThrowsAnyAsync<ArgumentException>(() => port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "", operation));
        await Assert.ThrowsAsync<ArgumentNullException>(() => port.ExecuteAsync("operator-1", ProjectId, I1, "key-1", "fp-1", null!));
    }

    private static Func<CancellationToken, Task<ExecuteSimulatorCommandResult>> Count(Action onRun, ExecuteSimulatorCommandResult result) =>
        _ =>
        {
            onRun();
            return Task.FromResult(result);
        };

    private static ExecuteSimulatorCommandResult Result(CommandStatus outcome, string? reasonCode = null) =>
        new(Guid.NewGuid(), outcome, reasonCode, reasonCode is null ? null : "Not executed.", 4, null, null, "corr-1");
}
