using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.CommandTests.Support;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Tank;
using static ScadaLattice.CommandTests.Support.CommandHandlerFixture;

namespace ScadaLattice.CommandTests.Application;

public class ExecuteSimulatorCommandHandlerTests
{
    private readonly CommandHandlerFixture _f = new();

    // ---- Success -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Operator_TurnsThePumpOn_CommandIsAppliedRecordedAndAudited()
    {
        var result = await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.Equal(CommandStatus.Succeeded, result.Outcome);
        Assert.Equal(InitialVersion + 1, result.StateVersion);
        Assert.Equal("corr-1", result.CorrelationId);

        var applied = Assert.Single(_f.Gateway.Applied);
        Assert.Equal((_f.I1, TankModelFactory.SetPumpCommand), (applied.InstanceId, applied.CommandId));
        Assert.True(applied.Args[TankModelFactory.EnabledArg].AsBoolean());

        var execution = Assert.Single(_f.RecordedAll());
        Assert.Equal(result.CommandExecutionId, execution.Id);
        Assert.Equal(CommandStatus.Succeeded, execution.Status);
        Assert.Equal(Operator, execution.ActorId);
        Assert.Equal(InitialVersion + 1, execution.ResultingStateVersion);
        Assert.Equal("corr-1", execution.CorrelationId);

        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal("command.execute", audit.Action);
        Assert.Equal(CommandAuditOutcomes.Succeeded, audit.Outcome);
        Assert.Null(audit.Reason);
        Assert.Equal(Operator, audit.ActorId);
        Assert.Equal(execution.Id, audit.CommandExecutionId);
        Assert.Equal((InitialVersion, InitialVersion + 1), (audit.PreviousStateVersion, audit.NewStateVersion));
        Assert.Equal("corr-1", audit.CorrelationId);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
    }

    // ---- Identity and permission (AT-SC-04, SC-S1) ---------------------------------------------------------------

    [Fact]
    public async Task Unauthenticated_IsDenied_WithoutAnyEffect()
    {
        _f.CurrentUser.UserId = null;

        await Assert.ThrowsAsync<UnauthenticatedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        AssertNoEffect(_f.I1);
        Assert.Empty(_f.RecordedAll());
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((null, CommandAuditOutcomes.Denied, "UNAUTHENTICATED"), (audit.ActorId, audit.Outcome, audit.Reason));
    }

    [Fact]
    public async Task Viewer_GetsForbidden_StateIsUnchanged_AndAuditNamesTheActorAndReason()
    {
        _f.CurrentUser.UserId = Viewer;

        await Assert.ThrowsAsync<ForbiddenException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        AssertNoEffect(_f.I1);
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((Viewer, CommandAuditOutcomes.Denied, "FORBIDDEN"), (audit.ActorId, audit.Outcome, audit.Reason));
        Assert.Equal("command.execute", audit.Action);
        Assert.Equal("corr-1", audit.CorrelationId);
    }

    [Fact]
    public async Task NonMember_GetsNotFound_SoTheProjectIsNotRevealed()
    {
        _f.CurrentUser.UserId = Outsider;

        await Assert.ThrowsAsync<CommandInstanceNotFoundException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        AssertNoEffect(_f.I1);
        Assert.Equal(CommandAuditOutcomes.Denied, Assert.Single(_f.Audit.Events).Outcome);
    }

    [Fact]
    public async Task InstanceOfAnotherProject_IsNotFound()
    {
        await Assert.ThrowsAsync<CommandInstanceNotFoundException>(() =>
            _f.Handler.HandleAsync(SetPump(_f.OtherProjectInstance)));

        AssertNoEffect(_f.OtherProjectInstance);
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((CommandAuditOutcomes.Failed, "INSTANCE_NOT_FOUND"), (audit.Outcome, audit.Reason));
    }

    // ---- Request shape and arguments -----------------------------------------------------------------------------

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    public async Task InvalidIdempotencyKey_IsRejected_BeforeAnythingIsRecorded(string key)
    {
        await Assert.ThrowsAsync<InvalidIdempotencyKeyException>(() => _f.Handler.HandleAsync(SetPump(_f.I1, key: key)));

        AssertNoEffect(_f.I1);
        Assert.Empty(_f.RecordedAll());
        Assert.Equal("IDEMPOTENCY_KEY_INVALID", Assert.Single(_f.Audit.Events).Reason);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ExpectedVersionBelowOne_IsABadRequest_BeforeAnythingIsRecorded(int expectedVersion)
    {
        var error = await Assert.ThrowsAsync<InvalidExpectedStateVersionException>(() =>
            _f.Handler.HandleAsync(SetPump(_f.I1, expectedVersion: expectedVersion)));

        Assert.Equal("STATE_VERSION_INVALID", error.Code);
        AssertNoEffect(_f.I1);
        Assert.Empty(_f.RecordedAll());
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((CommandAuditOutcomes.Failed, "STATE_VERSION_INVALID"), (audit.Outcome, audit.Reason));
        Assert.Null(audit.PreviousStateVersion);
    }

    [Fact]
    public async Task UnknownCommand_IsRecordedAsRejected_ButNotSavedForTheKey()
    {
        var command = SetPump(_f.I1) with { CommandId = "open_valve" };

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(command));

        Assert.Equal("COMMAND_UNKNOWN", error.Code);
        Assert.IsType<UnknownCommandException>(error.InnerException);
        Assert.Equal(CommandStatus.Rejected, error.Result.Outcome);
        Assert.Null(error.Result.StateVersion);
        AssertNoEffect(_f.I1);

        var execution = Assert.Single(_f.RecordedAll());
        Assert.Equal((error.CommandExecutionId, CommandStatus.Rejected, "COMMAND_UNKNOWN"), (execution.Id, execution.Status, execution.ReasonCode));
        Assert.Empty(execution.Args);
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((CommandAuditOutcomes.Failed, "COMMAND_UNKNOWN", execution.Id), (audit.Outcome, audit.Reason, audit.CommandExecutionId));

        // The key was not taken: the corrected request with the same key runs.
        Assert.True((await _f.Handler.HandleAsync(SetPump(_f.I1))).Succeeded);
    }

    [Fact]
    public async Task MissingCommandId_IsReportedWithoutARecord()
    {
        var command = SetPump(_f.I1) with { CommandId = null };

        await Assert.ThrowsAsync<UnknownCommandException>(() => _f.Handler.HandleAsync(command));

        AssertNoEffect(_f.I1);
        Assert.Empty(_f.RecordedAll());
        Assert.Equal("COMMAND_UNKNOWN", Assert.Single(_f.Audit.Events).Reason);
    }

    [Fact]
    public async Task WrongArgumentType_IsRejected_WithTheArgumentName()
    {
        var command = SetPump(_f.I1) with { Args = new Dictionary<string, object?> { ["enabled"] = 1.5 } };

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(command));

        Assert.Equal("COMMAND_ARGS_INVALID", error.Code);
        Assert.Equal("enabled", Assert.IsType<InvalidCommandArgumentsException>(error.InnerException).Argument);
        AssertNoEffect(_f.I1);
    }

    // ---- Repeated requests (AT-SC-06, SC-S3) ---------------------------------------------------------------------

    [Fact]
    public async Task SameKeyTwice_HasOneEffect_AndReturnsTheSameExecution()
    {
        var first = await _f.Handler.HandleAsync(SetPump(_f.I1));
        _f.Correlation.CorrelationId = "corr-2";
        var second = await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.Equal(first, second);
        Assert.Single(_f.Gateway.Applied);
        Assert.Single(_f.RecordedAll());
        Assert.Equal(InitialVersion + 1, _f.Gateway.StateOf(_f.I1).StateVersion);

        // Each request has its own audit event, both linked to the one execution.
        Assert.Equal(2, _f.Audit.Events.Count);
        Assert.All(_f.Audit.Events, audit => Assert.Equal(first.CommandExecutionId, audit.CommandExecutionId));
        Assert.Equal(new[] { "corr-1", "corr-2" }, _f.Audit.Events.Select(audit => audit.CorrelationId));
    }

    [Fact]
    public async Task SameKeyWithOtherArguments_IsAConflict_AndRunsNothing()
    {
        await _f.Handler.HandleAsync(SetPump(_f.I1, enabled: true));

        await Assert.ThrowsAsync<IdempotencyConflictException>(() => _f.Handler.HandleAsync(SetPump(_f.I1, enabled: false)));

        Assert.Single(_f.Gateway.Applied);
        Assert.Equal("IDEMPOTENCY_CONFLICT", _f.Audit.Events[^1].Reason);
    }

    [Fact]
    public async Task RepeatedPermissionCheck_DeniesAViewerReusingAnOperatorsKey()
    {
        await _f.Handler.HandleAsync(SetPump(_f.I1));
        _f.CurrentUser.UserId = Viewer;

        await Assert.ThrowsAsync<ForbiddenException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Single(_f.Gateway.Applied);
    }

    [Fact]
    public async Task RejectedOutcome_IsBoundToTheKey_EvenAfterTheInterlockIsCleared()
    {
        var ruleId = Guid.NewGuid();
        await _f.AddManualBlockAsync(_f.I1, active: true, ruleId: ruleId);
        var first = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        await _f.Rules.SetManualBlockAsync(ProjectId, ruleId, active: false);
        var second = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal(first.Result, second.Result);
        AssertNoEffect(_f.I1);

        // A new intent with a new key is checked again and now passes.
        var third = await _f.Handler.HandleAsync(SetPump(_f.I1, key: "key-2"));
        Assert.True(third.Succeeded);
    }

    [Fact]
    public async Task AuditFailureAfterSuccess_DoesNotRunTheCommandAgainOnRetry()
    {
        _f.Audit.FailNext = true;
        await Assert.ThrowsAsync<DependencyUnavailableException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        var retry = await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.True(retry.Succeeded);
        Assert.Single(_f.Gateway.Applied);
    }

    [Fact]
    public async Task RequestCancelledAfterTheCommandWasApplied_KeepsTheRecordTheAuditAndTheSavedResult()
    {
        using var cancellation = new CancellationTokenSource();
        _f.Gateway.AfterApply = cancellation.Cancel;

        var result = await _f.Handler.HandleAsync(SetPump(_f.I1), cancellation.Token);
        _f.Gateway.AfterApply = null;
        var retry = await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.True(result.Succeeded);
        Assert.Equal(result, retry);
        Assert.Single(_f.Gateway.Applied);
        Assert.Equal(CommandStatus.Succeeded, Assert.Single(_f.RecordedAll()).Status);
        Assert.Equal(2, _f.Audit.Events.Count);
        Assert.All(_f.Audit.Events, audit => Assert.Equal(CommandAuditOutcomes.Succeeded, audit.Outcome));
    }

    // ---- State, version and isolation (4.3) ----------------------------------------------------------------------

    [Fact]
    public async Task StaleExpectedVersion_IsAConflict_WithTheCurrentVersion()
    {
        _f.Gateway.Set(_f.I1, InstanceState.Running, 5);

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("STATE_VERSION_CONFLICT", error.Code);
        Assert.Equal(5, error.Result.StateVersion);
        Assert.Empty(_f.Gateway.Applied);
        Assert.Equal(5, _f.Gateway.StateOf(_f.I1).StateVersion);
    }

    [Theory]
    [InlineData(InstanceState.Ready)]
    [InlineData(InstanceState.Paused)]
    [InlineData(InstanceState.Stopped)]
    [InlineData(InstanceState.Error)]
    public async Task InstanceThatIsNotRunning_IsAStateConflict_WithTheCurrentState(InstanceState state)
    {
        _f.Gateway.Set(_f.I1, state, InitialVersion);

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("STATE_CONFLICT", error.Code);
        Assert.Equal(state, error.Result.CurrentState);
        AssertNoEffect(_f.I1, state);
    }

    [Fact]
    public async Task CommandOnI1_DoesNotChangeI2()
    {
        await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.All(_f.Gateway.Applied, applied => Assert.Equal(_f.I1, applied.InstanceId));
        Assert.Equal(InitialVersion, _f.Gateway.StateOf(_f.I2).StateVersion);
    }

    [Fact]
    public async Task TwoConcurrentCommandsWithTheSameVersion_OneSucceeds_TheOtherIsAConflict()
    {
        var bothRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reads = 0;
        _f.Gateway.AfterGetState = async () =>
        {
            if (Interlocked.Increment(ref reads) == 2)
            {
                bothRead.SetResult();
            }

            await bothRead.Task;
        };

        var first = Run(_f.Handler.HandleAsync(SetPump(_f.I1, enabled: true, key: "key-a")));
        var second = Run(_f.Handler.HandleAsync(SetPump(_f.I1, enabled: false, key: "key-b")));
        var outcomes = await Task.WhenAll(first, second);

        Assert.Single(outcomes, outcome => outcome == "SUCCEEDED");
        Assert.Single(outcomes, outcome => outcome == "STATE_VERSION_CONFLICT");
        Assert.Single(_f.Gateway.Applied);
        Assert.Equal(InitialVersion + 1, _f.Gateway.StateOf(_f.I1).StateVersion);

        static async Task<string> Run(Task<ExecuteSimulatorCommandResult> task)
        {
            try
            {
                await task;
                return "SUCCEEDED";
            }
            catch (CommandRejectedException rejected)
            {
                return rejected.Code;
            }
        }
    }

    // ---- Interlocks (SC-06 example) ------------------------------------------------------------------------------

    [Fact]
    public async Task ActiveProhibition_BlocksStartingThePump_AndExplainsWhy()
    {
        var ruleId = Guid.NewGuid();
        await _f.AddManualBlockAsync(_f.I1, active: true, ruleId: ruleId);

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("INTERLOCK_ACTIVE", error.Code);
        Assert.Equal(ruleId, error.Result.InterlockRuleId);
        Assert.Equal("Pump run is prohibited during maintenance.", error.Result.Reason);
        AssertNoEffect(_f.I1);

        var execution = Assert.Single(_f.RecordedAll());
        Assert.Equal((CommandStatus.Rejected, "INTERLOCK_ACTIVE"), (execution.Status, execution.ReasonCode));
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((CommandAuditOutcomes.Failed, "INTERLOCK_ACTIVE"), (audit.Outcome, audit.Reason));
    }

    [Fact]
    public async Task ActiveProhibition_StillAllowsStoppingThePump()
    {
        await _f.AddManualBlockAsync(_f.I1, active: true);

        var result = await _f.Handler.HandleAsync(SetPump(_f.I1, enabled: false));

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task InactiveProhibition_AllowsTheCommand()
    {
        await _f.AddManualBlockAsync(_f.I1, active: false);

        Assert.True((await _f.Handler.HandleAsync(SetPump(_f.I1))).Succeeded);
    }

    [Fact]
    public async Task ProhibitionOnI2_DoesNotBlockI1()
    {
        await _f.AddManualBlockAsync(_f.I2, active: true);

        Assert.True((await _f.Handler.HandleAsync(SetPump(_f.I1))).Succeeded);
    }

    [Fact]
    public async Task LevelRule_WithAGoodValueOverTheLimit_Blocks()
    {
        await _f.AddLevelRuleAsync(_f.I1, limit: 90);
        _f.Tags.Set(ProjectId, _f.I1, TankModelFactory.LevelTag, new CurrentTagValue(TagValue.Float(95), TagQuality.Good));

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("INTERLOCK_ACTIVE", error.Code);
        AssertNoEffect(_f.I1);
    }

    [Fact]
    public async Task LevelRule_WithAGoodValueUnderTheLimit_Allows()
    {
        await _f.AddLevelRuleAsync(_f.I1, limit: 90);
        _f.Tags.Set(ProjectId, _f.I1, TankModelFactory.LevelTag, new CurrentTagValue(TagValue.Float(52.5), TagQuality.Good));

        Assert.True((await _f.Handler.HandleAsync(SetPump(_f.I1))).Succeeded);
    }

    [Theory]
    [InlineData(TagQuality.Stale)]
    [InlineData(TagQuality.Bad)]
    [InlineData(TagQuality.Uncertain)]
    public async Task LevelRule_WithAnUntrustedValue_BlocksAsUnverifiable(TagQuality quality)
    {
        await _f.AddLevelRuleAsync(_f.I1, limit: 90);
        _f.Tags.Set(ProjectId, _f.I1, TankModelFactory.LevelTag, new CurrentTagValue(TagValue.Float(10), quality));

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("INTERLOCK_UNVERIFIABLE", error.Code);
        AssertNoEffect(_f.I1);
    }

    // ---- Simulator outcomes --------------------------------------------------------------------------------------

    [Fact]
    public async Task ModelRefusal_IsAFailure_AndChangesNothing()
    {
        _f.Gateway.RefuseNextWith = "The pump motor is overheated.";

        var error = await Assert.ThrowsAsync<CommandRejectedException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        Assert.Equal("SIMULATOR_REJECTED", error.Code);
        Assert.Equal(CommandStatus.Failed, error.Result.Outcome);
        Assert.Equal("The pump motor is overheated.", error.Result.Reason);
        AssertNoEffect(_f.I1);
        Assert.Equal(CommandStatus.Failed, Assert.Single(_f.RecordedAll()).Status);
    }

    [Fact]
    public async Task UnavailableSimulator_Is503_IsRecorded_AndTheKeyStaysFreeForARetry()
    {
        _f.Gateway.Unavailable = true;

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => _f.Handler.HandleAsync(SetPump(_f.I1)));

        var recorded = Assert.Single(_f.RecordedAll());
        Assert.Equal((CommandStatus.Rejected, "DEPENDENCY_UNAVAILABLE"), (recorded.Status, recorded.ReasonCode));
        var audit = Assert.Single(_f.Audit.Events);
        Assert.Equal((CommandAuditOutcomes.Failed, "DEPENDENCY_UNAVAILABLE", recorded.Id), (audit.Outcome, audit.Reason, audit.CommandExecutionId));

        _f.Gateway.Unavailable = false;
        var retry = await _f.Handler.HandleAsync(SetPump(_f.I1));

        Assert.True(retry.Succeeded);
        Assert.Single(_f.Gateway.Applied);
    }

    [Fact]
    public async Task SimulatorMissingFromTheCatalog_Is503()
    {
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), ProjectId, "conveyor-model", "belt-01", new Dictionary<string, double>());
        await _f.Instances.AddAsync(instance);

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => _f.Handler.HandleAsync(SetPump(instance.Id)));

        Assert.Empty(_f.Recorded(instance.Id));
        Assert.Equal("DEPENDENCY_UNAVAILABLE", Assert.Single(_f.Audit.Events).Reason);
    }

    /// <summary>NF-SC-04: the instance is exactly as before: same state, same version, no command applied.</summary>
    private void AssertNoEffect(Guid instanceId, InstanceState expectedState = InstanceState.Running)
    {
        Assert.DoesNotContain(_f.Gateway.Applied, applied => applied.InstanceId == instanceId);
        Assert.Equal(new InstanceRuntimeState(expectedState, InitialVersion), _f.Gateway.StateOf(instanceId));
    }
}
