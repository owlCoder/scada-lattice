using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.CommandTests.Domain;

public class CommandExecutionTests
{
    private static readonly DateTimeOffset ReceivedAt = new(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = ReceivedAt.AddMilliseconds(250);

    [Fact]
    public void Receive_StartsInReceived_WithCopiedRequest()
    {
        var args = new Dictionary<string, TagValue> { ["enabled"] = TagValue.Boolean(true) };

        var execution = Receive(args: args, actorId: "  operator-1  ");
        args["enabled"] = TagValue.Boolean(false);

        Assert.Equal(CommandStatus.Received, execution.Status);
        Assert.Equal("set_pump", execution.CommandId);
        Assert.Equal("operator-1", execution.ActorId);
        Assert.Equal("key-1", execution.IdempotencyKey);
        Assert.Equal(3, execution.ExpectedStateVersion);
        Assert.Equal(ReceivedAt, execution.ReceivedAt);
        Assert.Equal(TagValue.Boolean(true), execution.Args["enabled"]);
        Assert.False(execution.IsCompleted);
        Assert.Null(execution.CompletedAt);
        Assert.Null(execution.ReasonCode);
        Assert.Null(execution.Reason);
    }

    [Fact]
    public void HappyPath_MovesThroughEveryStatus()
    {
        var execution = Receive();

        execution.MarkValidated();
        Assert.Equal(CommandStatus.Validated, execution.Status);
        execution.Accept();
        Assert.Equal(CommandStatus.Accepted, execution.Status);
        execution.StartExecuting();
        Assert.Equal(CommandStatus.Executing, execution.Status);
        execution.Succeed(Later, 4);

        Assert.Equal(CommandStatus.Succeeded, execution.Status);
        Assert.True(execution.IsCompleted);
        Assert.Equal(Later, execution.CompletedAt);
        Assert.Null(execution.ReasonCode);
        Assert.Equal(4, execution.ResultingStateVersion);
    }

    [Fact]
    public void Receive_KeepsCorrelationId_AndHasNoResultingVersion()
    {
        var execution = Receive(correlationId: "req-0019");

        Assert.Equal("req-0019", execution.CorrelationId);
        Assert.Null(execution.ResultingStateVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("req\n0019")]
    public void InvalidCorrelationId_IsRefused(string? correlationId)
    {
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(correlationId: correlationId));
    }

    [Fact]
    public void TooLongCorrelationId_IsRefused()
    {
        Assert.Throws<InvalidCommandExecutionException>(() =>
            Receive(correlationId: new string('c', CommandExecution.MaxCorrelationIdLength + 1)));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    public void Succeed_WithoutANewerStateVersion_IsRefusedAndChangesNothing(int resultingStateVersion)
    {
        var execution = Executing();

        Assert.Throws<InvalidCommandExecutionException>(() => execution.Succeed(Later, resultingStateVersion));
        Assert.Equal(CommandStatus.Executing, execution.Status);
        Assert.Null(execution.ResultingStateVersion);
        Assert.Null(execution.CompletedAt);
    }

    [Fact]
    public void FailedAndRejectedExecutions_HaveNoResultingVersion()
    {
        var failed = Executing();
        failed.Fail("SIMULATOR_REJECTED", "The model refused the command.", Later);

        var rejected = Receive();
        rejected.Reject("STATE_VERSION_CONFLICT", "The state version changed.", Later);

        Assert.Null(failed.ResultingStateVersion);
        Assert.Null(rejected.ResultingStateVersion);
    }

    [Fact]
    public void Fail_AfterExecuting_KeepsReason()
    {
        var execution = Executing();

        execution.Fail("SIMULATOR_REJECTED", "  Tank is full.  ", Later);

        Assert.Equal(CommandStatus.Failed, execution.Status);
        Assert.Equal("SIMULATOR_REJECTED", execution.ReasonCode);
        Assert.Equal("Tank is full.", execution.Reason);
        Assert.Equal(Later, execution.CompletedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Reject_IsAllowedBeforeExecution(int stepsBeforeReject)
    {
        var execution = Receive();
        if (stepsBeforeReject >= 1)
        {
            execution.MarkValidated();
        }

        if (stepsBeforeReject >= 2)
        {
            execution.Accept();
        }

        execution.Reject("INTERLOCK_ACTIVE", "Pump run is prohibited.", Later);

        Assert.Equal(CommandStatus.Rejected, execution.Status);
        Assert.True(execution.IsCompleted);
        Assert.Equal("INTERLOCK_ACTIVE", execution.ReasonCode);
        Assert.Equal("Pump run is prohibited.", execution.Reason);
    }

    [Fact]
    public void Reject_WhileExecuting_IsRefusedAndChangesNothing()
    {
        var execution = Executing();

        Assert.Throws<InvalidCommandExecutionException>(() =>
            execution.Reject("INTERLOCK_ACTIVE", "Too late.", Later));

        Assert.Equal(CommandStatus.Executing, execution.Status);
        Assert.Null(execution.ReasonCode);
        Assert.Null(execution.CompletedAt);
    }

    [Fact]
    public void SkippingAStatus_IsRefused()
    {
        var execution = Receive();

        Assert.Throws<InvalidCommandExecutionException>(execution.Accept);
        Assert.Throws<InvalidCommandExecutionException>(execution.StartExecuting);
        Assert.Throws<InvalidCommandExecutionException>(() => execution.Succeed(Later, 4));
        Assert.Throws<InvalidCommandExecutionException>(() => execution.Fail("X", "Reason.", Later));
        Assert.Equal(CommandStatus.Received, execution.Status);
    }

    [Fact]
    public void CompletedExecution_CannotChange()
    {
        var execution = Receive();
        execution.Reject("COMMAND_UNKNOWN", "Unknown command.", Later);

        Assert.Throws<InvalidCommandExecutionException>(execution.MarkValidated);
        Assert.Throws<InvalidCommandExecutionException>(() => execution.Reject("OTHER", "Again.", Later));
        Assert.Equal("COMMAND_UNKNOWN", execution.ReasonCode);
    }

    [Fact]
    public void RepeatingAStatus_IsRefused()
    {
        var execution = Receive();
        execution.MarkValidated();

        Assert.Throws<InvalidCommandExecutionException>(execution.MarkValidated);
    }

    [Theory]
    [InlineData(null, "Reason.")]
    [InlineData("  ", "Reason.")]
    [InlineData("CODE", null)]
    [InlineData("CODE", "   ")]
    public void Reject_WithoutReason_IsRefused(string? reasonCode, string? reason)
    {
        var execution = Receive();

        Assert.Throws<InvalidCommandExecutionException>(() => execution.Reject(reasonCode, reason, Later));
        Assert.Equal(CommandStatus.Received, execution.Status);
    }

    [Fact]
    public void LongReason_IsShortened()
    {
        var execution = Executing();

        execution.Fail("SIMULATOR_REJECTED", new string('x', CommandExecution.MaxReasonLength + 50), Later);

        Assert.Equal(CommandExecution.MaxReasonLength, execution.Reason!.Length);
    }

    [Fact]
    public void Completion_BeforeReceiveTime_IsRefused()
    {
        var execution = Executing();

        Assert.Throws<InvalidCommandExecutionException>(() => execution.Succeed(ReceivedAt.AddTicks(-1), 4));
        Assert.Equal(CommandStatus.Executing, execution.Status);
    }

    [Fact]
    public void NonUtcTimestamps_AreRefused()
    {
        var local = new DateTimeOffset(2026, 12, 6, 11, 0, 0, TimeSpan.FromHours(1));

        Assert.Throws<InvalidCommandExecutionException>(() => Receive(receivedAt: local));
        Assert.Throws<InvalidCommandExecutionException>(() => Executing().Succeed(local, 4));
    }

    [Fact]
    public void MissingIds_AreRefused()
    {
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(id: Guid.Empty));
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(projectId: Guid.Empty));
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(instanceId: Guid.Empty));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("set\npump")]
    public void InvalidCommandId_IsRefused(string? commandId)
    {
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(commandId: commandId));
    }

    [Fact]
    public void TooLongCommandId_IsRefused()
    {
        Assert.Throws<InvalidCommandExecutionException>(() =>
            Receive(commandId: new string('c', CommandExecution.MaxCommandIdLength + 1)));
    }

    [Fact]
    public void InvalidIdempotencyKey_IsRefused()
    {
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(idempotencyKey: ""));
        Assert.Throws<InvalidCommandExecutionException>(() =>
            Receive(idempotencyKey: new string('k', CommandExecution.MaxIdempotencyKeyLength + 1)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ExpectedStateVersionBelowOne_IsRefused(int version)
    {
        Assert.Throws<InvalidCommandExecutionException>(() => Receive(expectedStateVersion: version));
    }

    [Fact]
    public void MissingActor_IsRefused()
    {
        Assert.Throws<InvalidExternalUserIdException>(() => Receive(actorId: " "));
    }

    [Fact]
    public void NullArgumentValue_IsRefused()
    {
        var args = new Dictionary<string, TagValue> { ["enabled"] = null! };

        Assert.Throws<InvalidCommandExecutionException>(() => Receive(args: args));
    }

    [Fact]
    public void ErrorCodes_MatchTheApiContract()
    {
        Assert.Equal("COMMAND_UNKNOWN", new UnknownCommandException().Code);
        Assert.Equal("COMMAND_ARGS_INVALID", new InvalidCommandArgumentsException("enabled", "Missing.").Code);
        Assert.Equal("COMMAND_EXECUTION_INVALID", new InvalidCommandExecutionException("Bad.").Code);

        var outOfRange = new CommandArgumentOutOfRangeException("flow", 0, 2.5);
        Assert.Equal("COMMAND_ARG_OUT_OF_RANGE", outOfRange.Code);
        Assert.Equal("flow", outOfRange.Argument);
        Assert.Equal(0, outOfRange.Min);
        Assert.Equal(2.5, outOfRange.Max);
    }

    private static CommandExecution Executing()
    {
        var execution = Receive();
        execution.MarkValidated();
        execution.Accept();
        execution.StartExecuting();
        return execution;
    }

    private static CommandExecution Receive(
        Guid? id = null,
        Guid? projectId = null,
        Guid? instanceId = null,
        string? commandId = "set_pump",
        IReadOnlyDictionary<string, TagValue>? args = null,
        string? actorId = "operator-1",
        string? idempotencyKey = "key-1",
        int expectedStateVersion = 3,
        string? correlationId = "corr-1",
        DateTimeOffset? receivedAt = null) =>
        CommandExecution.Receive(
            id ?? Guid.NewGuid(),
            projectId ?? Guid.NewGuid(),
            instanceId ?? Guid.NewGuid(),
            commandId,
            args ?? new Dictionary<string, TagValue> { ["enabled"] = TagValue.Boolean(true) },
            actorId,
            idempotencyKey,
            expectedStateVersion,
            correlationId,
            receivedAt ?? ReceivedAt);
}
