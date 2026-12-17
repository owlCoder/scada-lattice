using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.CommandTests.Application;

public class CommandContractsTests
{
    [Theory]
    [InlineData(InstanceState.Running, true)]
    [InlineData(InstanceState.Created, false)]
    [InlineData(InstanceState.Ready, false)]
    [InlineData(InstanceState.Paused, false)]
    [InlineData(InstanceState.Stopped, false)]
    [InlineData(InstanceState.Error, false)]
    public void OnlyARunningInstance_AcceptsCommands(InstanceState state, bool accepts)
    {
        Assert.Equal(accepts, CommandInstanceRules.AcceptsCommands(state));
    }

    [Fact]
    public void ReasonCodes_MatchTheApiContract()
    {
        Assert.Equal("COMMAND_UNKNOWN", CommandReasonCodes.CommandUnknown);
        Assert.Equal("COMMAND_ARGS_INVALID", CommandReasonCodes.ArgumentsInvalid);
        Assert.Equal("COMMAND_ARG_OUT_OF_RANGE", CommandReasonCodes.ArgumentOutOfRange);
        Assert.Equal("STATE_CONFLICT", CommandReasonCodes.StateConflict);
        Assert.Equal("STATE_VERSION_CONFLICT", CommandReasonCodes.StateVersionConflict);
        Assert.Equal("INTERLOCK_ACTIVE", CommandReasonCodes.InterlockActive);
        Assert.Equal("INTERLOCK_UNVERIFIABLE", CommandReasonCodes.InterlockUnverifiable);
        Assert.Equal("SIMULATOR_REJECTED", CommandReasonCodes.SimulatorRejected);
        Assert.Equal("DEPENDENCY_UNAVAILABLE", CommandReasonCodes.DependencyUnavailable);
    }

    [Fact]
    public void ErrorCodes_MatchTheApiContract()
    {
        Assert.Equal("INSTANCE_NOT_FOUND", new CommandInstanceNotFoundException().Code);
        Assert.Equal("STATE_VERSION_INVALID", new InvalidExpectedStateVersionException().Code);
        Assert.Equal("COMMAND_EXECUTION_DUPLICATE", new DuplicateCommandExecutionException(Guid.NewGuid()).Code);

        var query = new InvalidCommandQueryException("pageSize", "Too large.");
        Assert.Equal("COMMAND_QUERY_INVALID", query.Code);
        Assert.Equal("pageSize", query.Field);
    }

    [Fact]
    public void AuditEvent_UsesTheReservedAction()
    {
        var auditEvent = new CommandAuditEvent(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            "operator-2",
            Guid.NewGuid(),
            Guid.NewGuid(),
            CommandExecutionId: null,
            CommandId: "set_pump",
            CommandAuditOutcomes.Denied,
            "FORBIDDEN",
            "req-0019",
            PreviousStateVersion: null,
            NewStateVersion: null);

        Assert.Equal("command.execute", auditEvent.Action);
        Assert.Equal("SUCCEEDED", CommandAuditOutcomes.Succeeded);
        Assert.Equal("DENIED", CommandAuditOutcomes.Denied);
        Assert.Equal("FAILED", CommandAuditOutcomes.Failed);
    }

    [Fact]
    public void RejectedException_CarriesTheResultAndItsReasonCode()
    {
        var inner = new InvalidCommandArgumentsException("enabled", "Missing.");
        var result = Result(CommandStatus.Rejected, CommandReasonCodes.ArgumentsInvalid, "Missing.");

        var exception = new CommandRejectedException(result, inner);

        Assert.Equal("COMMAND_ARGS_INVALID", exception.Code);
        Assert.Equal(result.CommandExecutionId, exception.CommandExecutionId);
        Assert.Same(result, exception.Result);
        Assert.Same(inner, exception.InnerException);
        Assert.Equal("Missing.", exception.Message);
    }

    [Fact]
    public void RejectedException_RefusesASuccessOrAMissingReasonCode()
    {
        Assert.Throws<ArgumentException>(() =>
            new CommandRejectedException(Result(CommandStatus.Succeeded, null, null)));
        Assert.Throws<ArgumentException>(() =>
            new CommandRejectedException(Result(CommandStatus.Rejected, null, "No code.")));
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1, 0)]
    [InlineData(1, CommandExecutionPage.MaxPageSize + 1)]
    public void InvalidPage_IsRefused(int page, int pageSize)
    {
        Assert.Throws<InvalidCommandQueryException>(() => CommandExecutionPage.RequireValid(page, pageSize));
    }

    [Fact]
    public void GatewayOutcomes_KeepStateAndVersion()
    {
        var applied = InstanceCommandOutcome.Applied(InstanceState.Running, 4);
        var refused = InstanceCommandOutcome.RejectedByModel(InstanceState.Running, 3, "Pump is broken.");
        var conflict = InstanceCommandOutcome.VersionConflict(InstanceState.Running, 5);
        var notRunning = InstanceCommandOutcome.StateConflict(InstanceState.Paused, 3);

        Assert.Equal((InstanceCommandOutcomeKind.Applied, 4), (applied.Kind, applied.StateVersion));
        Assert.Equal("Pump is broken.", refused.Reason);
        Assert.Equal(InstanceCommandOutcomeKind.VersionConflict, conflict.Kind);
        Assert.Equal((InstanceCommandOutcomeKind.StateConflict, InstanceState.Paused), (notRunning.Kind, notRunning.State));
    }

    private static ExecuteSimulatorCommandResult Result(CommandStatus outcome, string? reasonCode, string? reason) =>
        new(Guid.NewGuid(), outcome, reasonCode, reason, StateVersion: 3, CurrentState: null, InterlockRuleId: null, "corr-1");
}
