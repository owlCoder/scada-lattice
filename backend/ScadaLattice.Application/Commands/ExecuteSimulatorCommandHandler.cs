using System.Runtime.ExceptionServices;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Runs a command on a simulator instance (SC-06, specification Annex B: <c>ExecuteSimulatorCommand</c>). Checks run
/// in a fixed order and every one of them runs before the model is called, so a refused command has no effect
/// (NF-SC-04): identity, permission, instance, idempotency key, command and arguments, repeated request, instance
/// state, state version, interlock rules; only then the gateway applies the command.
/// </summary>
/// <remarks>
/// Nothing here knows a concrete process: commands, argument types and ranges come from the simulator manifest and
/// interlocks are data (specification 3.2). Every request writes one audit event, after the outcome is final, so an
/// audit delivery failure never runs a command twice: the result is already saved for the idempotency key.
/// </remarks>
public sealed class ExecuteSimulatorCommandHandler
{
    private const string StateConflictReason = "The instance does not accept commands in its current state.";
    private const string StateVersionConflictReason = "The instance state has changed. Reload it and try again.";
    private const string SimulatorRejectedReason = "The simulator refused the command.";
    private const string DependencyUnavailableReason = "The simulator is not available. Nothing was executed.";

    private readonly ICurrentUser _currentUser;
    private readonly ICorrelationContext _correlation;
    private readonly ICommandAuthorizationPort _authorization;
    private readonly ISimulatorInstanceRepository _instances;
    private readonly ISimulatorCatalog _catalog;
    private readonly ICommandIdempotencyPort _idempotency;
    private readonly IInstanceCommandGateway _gateway;
    private readonly CommandInterlockGuard _interlocks;
    private readonly ICommandExecutionRepository _executions;
    private readonly ICommandAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public ExecuteSimulatorCommandHandler(
        ICurrentUser currentUser,
        ICorrelationContext correlation,
        ICommandAuthorizationPort authorization,
        ISimulatorInstanceRepository instances,
        ISimulatorCatalog catalog,
        ICommandIdempotencyPort idempotency,
        IInstanceCommandGateway gateway,
        CommandInterlockGuard interlocks,
        ICommandExecutionRepository executions,
        ICommandAuditPort audit,
        TimeProvider timeProvider)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _idempotency = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _interlocks = interlocks ?? throw new ArgumentNullException(nameof(interlocks));
        _executions = executions ?? throw new ArgumentNullException(nameof(executions));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>
    /// Returns the result of a succeeded command. Throws <see cref="CommandRejectedException"/> when the command was
    /// recorded but did not succeed, and the shared exceptions for failures before anything is recorded.
    /// </summary>
    public async Task<ExecuteSimulatorCommandResult> HandleAsync(
        ExecuteSimulatorCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var correlationId = _correlation.CorrelationId;

        // 1. Identity, never from the request body.
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await AuditAsync(command, null, null, CommandAuditOutcomes.Denied, UnauthenticatedException.ErrorCode, null, cancellationToken);
            throw new UnauthenticatedException();
        }

        // 2. Permission, before anything of the project is read. A non-member gets 404 so the project is not revealed.
        var access = await _authorization.CheckAsync(userId, command.ProjectId, cancellationToken);
        if (access != CommandAccess.Allowed)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Denied, ForbiddenException.ErrorCode, null, cancellationToken);
            throw access == CommandAccess.NotMember ? new CommandInstanceNotFoundException() : new ForbiddenException();
        }

        // 3. The instance must exist in this project, and its simulator must be available.
        var instance = command.ProjectId == Guid.Empty || command.InstanceId == Guid.Empty
            ? null
            : await _instances.GetAsync(command.ProjectId, command.InstanceId, cancellationToken);
        if (instance is null)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, CommandInstanceNotFoundException.ErrorCode, null, cancellationToken);
            throw new CommandInstanceNotFoundException();
        }

        var factory = _catalog.Find(instance.DefinitionId);
        if (factory is null)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, DependencyUnavailableException.ErrorCode, null, cancellationToken);
            throw new DependencyUnavailableException();
        }

        // 4. Request shape: idempotency key and expected state version.
        string key;
        try
        {
            key = IdempotencyKeyRules.Require(command.IdempotencyKey);
        }
        catch (InvalidIdempotencyKeyException invalidKey)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, invalidKey.Code, null, cancellationToken);
            throw;
        }

        if (command.ExpectedStateVersion < 1)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, InvalidCommandExecutionException.ErrorCode, null, cancellationToken);
            throw new InvalidCommandExecutionException("Expected state version must be at least 1.");
        }

        // 5. Command and arguments against the manifest. A rejection is recorded, but never saved for the key.
        ValidatedCommand validated;
        try
        {
            validated = CommandArgumentValidator.Validate(factory.Manifest, command.CommandId, command.Args);
        }
        catch (CommandException invalid) when (invalid is UnknownCommandException
            or InvalidCommandArgumentsException or CommandArgumentOutOfRangeException)
        {
            ExecuteSimulatorCommandResult rejected;
            try
            {
                rejected = await RecordArgumentRejectionAsync(command, userId, key, correlationId, invalid, cancellationToken);
            }
            catch (InvalidCommandExecutionException)
            {
                // The request cannot even be recorded, for example it has no command id: report the original error.
                await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, invalid.Code, null, cancellationToken);
                ExceptionDispatchInfo.Capture(invalid).Throw();
                throw;
            }

            await AuditAsync(command, userId, rejected.CommandExecutionId, CommandAuditOutcomes.Failed, invalid.Code, null, cancellationToken);
            throw new CommandRejectedException(rejected, invalid);
        }

        // 6. A repeated request gets the saved outcome before the state version is checked: after a success the version
        //    has already moved on, and the repeat must not turn into a conflict.
        var fingerprint = CommandFingerprint.Compute(validated.Descriptor.Id, validated.TagArgs, command.ExpectedStateVersion);
        var run = new RunState();
        ExecuteSimulatorCommandResult result;
        try
        {
            result = await _idempotency.ExecuteAsync(
                userId,
                command.ProjectId,
                command.InstanceId,
                key,
                fingerprint,
                token => RunAsync(command, validated, userId, key, correlationId, run, token),
                cancellationToken);
        }
        catch (IdempotencyConflictException conflict)
        {
            await AuditAsync(command, userId, null, CommandAuditOutcomes.Failed, conflict.Code, null, cancellationToken);
            throw;
        }
        catch (DependencyUnavailableException unavailable)
        {
            await AuditAsync(command, userId, run.RecordedExecutionId, CommandAuditOutcomes.Failed, unavailable.Code, null, cancellationToken);
            throw;
        }

        // A repeat gets its own audit event with its own correlation id, linked to the same execution. The outcome is
        // final, so a cancelled request must not leave an executed command without its audit event.
        await AuditAsync(
            command,
            userId,
            result.CommandExecutionId,
            result.Succeeded ? CommandAuditOutcomes.Succeeded : CommandAuditOutcomes.Failed,
            result.ReasonCode,
            result.Succeeded ? result.StateVersion : null,
            CancellationToken.None);

        if (!result.Succeeded)
        {
            throw new CommandRejectedException(result);
        }

        return result;
    }

    /// <summary>Steps 7 to 9: state, version and interlocks, then the gateway. Runs once per idempotency key.</summary>
    private async Task<ExecuteSimulatorCommandResult> RunAsync(
        ExecuteSimulatorCommand command,
        ValidatedCommand validated,
        string userId,
        string key,
        string correlationId,
        RunState run,
        CancellationToken cancellationToken)
    {
        var commandId = validated.Descriptor.Id;
        var execution = CommandExecution.Receive(
            Guid.NewGuid(),
            command.ProjectId,
            command.InstanceId,
            commandId,
            validated.TagArgs,
            userId,
            key,
            command.ExpectedStateVersion,
            correlationId,
            Now());
        execution.MarkValidated();

        try
        {
            // 7. Early state and version check for a clear error. The gateway repeats it atomically below.
            var current = await _gateway.GetStateAsync(command.ProjectId, command.InstanceId, cancellationToken);
            if (!CommandInstanceRules.AcceptsCommands(current.State))
            {
                return await RejectAsync(execution, CommandReasonCodes.StateConflict, StateConflictReason, current.StateVersion, current.State, null, cancellationToken);
            }

            if (current.StateVersion != command.ExpectedStateVersion)
            {
                return await RejectAsync(execution, CommandReasonCodes.StateVersionConflict, StateVersionConflictReason, current.StateVersion, null, null, cancellationToken);
            }

            // 8. Interlock rules. A rule that cannot be verified blocks the command.
            var decision = await _interlocks.CheckAsync(command.ProjectId, command.InstanceId, commandId, validated.TagArgs, cancellationToken);
            if (decision.IsBlocked)
            {
                return await RejectAsync(execution, decision.ReasonCode!, decision.Description!, current.StateVersion, null, decision.RuleId, cancellationToken);
            }

            // 9. The gateway checks state and version again and applies the command in one atomic step.
            execution.Accept();
            var outcome = await _gateway.ExecuteAsync(
                command.ProjectId,
                command.InstanceId,
                commandId,
                validated.Args,
                command.ExpectedStateVersion,
                cancellationToken);

            // The model has been called. From here the record must be kept even if the caller cancels the request,
            // otherwise an applied command would have no history, no audit and no saved result for its key.
            switch (outcome.Kind)
            {
                case InstanceCommandOutcomeKind.Applied:
                    execution.StartExecuting();
                    execution.Succeed(Now(), outcome.StateVersion);
                    return await SaveAsync(execution, outcome.StateVersion, null, null, CancellationToken.None);

                case InstanceCommandOutcomeKind.RejectedByModel:
                    execution.StartExecuting();
                    execution.Fail(CommandReasonCodes.SimulatorRejected, outcome.Reason ?? SimulatorRejectedReason, Now());
                    return await SaveAsync(execution, outcome.StateVersion, null, null, CancellationToken.None);

                case InstanceCommandOutcomeKind.StateConflict:
                    return await RejectAsync(execution, CommandReasonCodes.StateConflict, StateConflictReason, outcome.StateVersion, outcome.State, null, cancellationToken);

                default:
                    return await RejectAsync(execution, CommandReasonCodes.StateVersionConflict, StateVersionConflictReason, outcome.StateVersion, null, null, cancellationToken);
            }
        }
        catch (DependencyUnavailableException) when (!execution.IsCompleted)
        {
            // The gateway guarantees nothing changed, so the command is recorded as rejected before execution.
            // The exception leaves the idempotency port, so the key stays free for a retry.
            execution.Reject(CommandReasonCodes.DependencyUnavailable, DependencyUnavailableReason, Now());
            await _executions.AddAsync(execution, cancellationToken);
            run.RecordedExecutionId = execution.Id;
            throw;
        }
    }

    private async Task<ExecuteSimulatorCommandResult> RecordArgumentRejectionAsync(
        ExecuteSimulatorCommand command,
        string userId,
        string key,
        string correlationId,
        CommandException invalid,
        CancellationToken cancellationToken)
    {
        // Arguments that failed the check are not typed values, so the record keeps none of them.
        var execution = CommandExecution.Receive(
            Guid.NewGuid(),
            command.ProjectId,
            command.InstanceId,
            command.CommandId,
            new Dictionary<string, TagValue>(),
            userId,
            key,
            command.ExpectedStateVersion,
            correlationId,
            Now());
        execution.Reject(invalid.Code, invalid.Message, Now());
        return await SaveAsync(execution, null, null, null, cancellationToken);
    }

    private Task<ExecuteSimulatorCommandResult> RejectAsync(
        CommandExecution execution,
        string reasonCode,
        string reason,
        int stateVersion,
        InstanceState? currentState,
        Guid? interlockRuleId,
        CancellationToken cancellationToken)
    {
        execution.Reject(reasonCode, reason, Now());
        return SaveAsync(execution, stateVersion, currentState, interlockRuleId, cancellationToken);
    }

    private async Task<ExecuteSimulatorCommandResult> SaveAsync(
        CommandExecution execution,
        int? stateVersion,
        InstanceState? currentState,
        Guid? interlockRuleId,
        CancellationToken cancellationToken)
    {
        await _executions.AddAsync(execution, cancellationToken);
        return new ExecuteSimulatorCommandResult(
            execution.Id,
            execution.Status,
            execution.ReasonCode,
            execution.Reason,
            stateVersion,
            currentState,
            interlockRuleId,
            execution.CorrelationId);
    }

    private Task AuditAsync(
        ExecuteSimulatorCommand command,
        string? actorId,
        Guid? executionId,
        string outcome,
        string? reason,
        int? newStateVersion,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(
            new CommandAuditEvent(
                EventId: Guid.NewGuid(),
                OccurredAt: Now(),
                ActorId: actorId,
                ProjectId: command.ProjectId,
                InstanceId: command.InstanceId,
                CommandExecutionId: executionId,
                CommandId: command.CommandId,
                Outcome: outcome,
                Reason: outcome == CommandAuditOutcomes.Succeeded ? null : reason,
                CorrelationId: _correlation.CorrelationId,
                PreviousStateVersion: command.ExpectedStateVersion >= 1 ? command.ExpectedStateVersion : null,
                NewStateVersion: newStateVersion),
            cancellationToken);

    private DateTimeOffset Now() => _timeProvider.GetUtcNow();

    /// <summary>Carries what the run inside the idempotency port recorded before it threw.</summary>
    private sealed class RunState
    {
        public Guid? RecordedExecutionId { get; set; }
    }
}
