using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Commands;

/// <summary>
/// One attempt to run a command on a simulator instance, with its full outcome (specification 4.1 and 4.2).
/// It starts in <see cref="CommandStatus.Received"/> and moves only along the lifecycle in <see cref="CommandStatus"/>.
/// A rejection or failure keeps a reason code and a readable reason for the GUI and the audit log.
/// Argument values are typed like tag values, because a command changes the state the tags report.
/// </summary>
public sealed class CommandExecution
{
    public const int MaxCommandIdLength = 64;
    public const int MaxIdempotencyKeyLength = 128;
    public const int MaxReasonCodeLength = 64;
    public const int MaxReasonLength = 512;
    public const int MaxCorrelationIdLength = 128;

    private CommandExecution(
        Guid id,
        Guid projectId,
        Guid instanceId,
        string commandId,
        IReadOnlyDictionary<string, TagValue> args,
        string actorId,
        string idempotencyKey,
        int expectedStateVersion,
        string correlationId,
        DateTimeOffset receivedAt)
    {
        Id = id;
        ProjectId = projectId;
        InstanceId = instanceId;
        CommandId = commandId;
        Args = args;
        ActorId = actorId;
        IdempotencyKey = idempotencyKey;
        ExpectedStateVersion = expectedStateVersion;
        CorrelationId = correlationId;
        ReceivedAt = receivedAt;
        Status = CommandStatus.Received;
    }

    /// <summary>The commandExecutionId returned to the client and linked from the audit event.</summary>
    public Guid Id { get; }

    public Guid ProjectId { get; }

    public Guid InstanceId { get; }

    /// <summary>The command as the simulator manifest declares it, for example <c>set_pump</c>.</summary>
    public string CommandId { get; }

    public IReadOnlyDictionary<string, TagValue> Args { get; }

    /// <summary>Opaque user id from SC-12 of the person who sent the command.</summary>
    public string ActorId { get; }

    /// <summary>The client key that makes a repeated request run at most once.</summary>
    public string IdempotencyKey { get; }

    /// <summary>The instance state version the client saw when it sent the command.</summary>
    public int ExpectedStateVersion { get; }

    /// <summary>
    /// Identifier of the request that sent the command. The audit event of its final outcome carries the same value,
    /// so a search by correlationId links the command and its result (SC-09). A repeated request has its own id.
    /// </summary>
    public string CorrelationId { get; }

    /// <summary>
    /// The instance state version the successful command produced, otherwise null. A command that was rejected or
    /// failed changed nothing, so it has no resulting version.
    /// </summary>
    public int? ResultingStateVersion { get; private set; }

    public CommandStatus Status { get; private set; }

    public DateTimeOffset ReceivedAt { get; }

    /// <summary>When the execution reached a final status, otherwise null.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Machine-readable reason of a rejection or failure, for example <c>INTERLOCK_ACTIVE</c>.</summary>
    public string? ReasonCode { get; private set; }

    /// <summary>
    /// Readable reason of a rejection or failure, shown in the GUI and written to the audit log.
    /// A reason longer than <see cref="MaxReasonLength"/> characters is shortened.
    /// </summary>
    public string? Reason { get; private set; }

    /// <summary>Whether the execution has a final outcome and can no longer change.</summary>
    public bool IsCompleted => Status is CommandStatus.Succeeded or CommandStatus.Failed or CommandStatus.Rejected;

    public static CommandExecution Receive(
        Guid id,
        Guid projectId,
        Guid instanceId,
        string? commandId,
        IReadOnlyDictionary<string, TagValue> args,
        string? actorId,
        string? idempotencyKey,
        int expectedStateVersion,
        string? correlationId,
        DateTimeOffset receivedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(args);

        if (id == Guid.Empty)
        {
            throw new InvalidCommandExecutionException("Command execution id is required.");
        }

        if (projectId == Guid.Empty)
        {
            throw new InvalidCommandExecutionException("Project id is required.");
        }

        if (instanceId == Guid.Empty)
        {
            throw new InvalidCommandExecutionException("Instance id is required.");
        }

        if (string.IsNullOrEmpty(commandId) || commandId.Length > MaxCommandIdLength || commandId.Any(char.IsControl))
        {
            throw new InvalidCommandExecutionException(
                $"Command id is required and must have at most {MaxCommandIdLength} characters without control characters.");
        }

        if (string.IsNullOrEmpty(idempotencyKey) || idempotencyKey.Length > MaxIdempotencyKeyLength)
        {
            throw new InvalidCommandExecutionException(
                $"Idempotency key is required and must have at most {MaxIdempotencyKeyLength} characters.");
        }

        if (expectedStateVersion < 1)
        {
            throw new InvalidCommandExecutionException("Expected state version must be at least 1.");
        }

        if (string.IsNullOrWhiteSpace(correlationId)
            || correlationId.Length > MaxCorrelationIdLength
            || correlationId.Any(char.IsControl))
        {
            throw new InvalidCommandExecutionException(
                $"Correlation id is required and must have at most {MaxCorrelationIdLength} characters without control characters.");
        }

        var copiedArgs = new Dictionary<string, TagValue>(StringComparer.Ordinal);
        foreach (var (name, value) in args)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new InvalidCommandExecutionException("Argument names cannot be empty.");
            }

            copiedArgs[name] = value ?? throw new InvalidCommandExecutionException("Argument values cannot be null.");
        }

        return new CommandExecution(
            id,
            projectId,
            instanceId,
            commandId,
            copiedArgs,
            ExternalUserIdRules.Normalize(actorId),
            idempotencyKey,
            expectedStateVersion,
            correlationId,
            RequireUtc(receivedAtUtc, nameof(receivedAtUtc)));
    }

    /// <summary>Identity, authorization, command, argument types and ranges passed.</summary>
    public void MarkValidated() => MoveTo(CommandStatus.Validated, CommandStatus.Received);

    /// <summary>Instance state, state version and interlocks allow the command.</summary>
    public void Accept() => MoveTo(CommandStatus.Accepted, CommandStatus.Validated);

    /// <summary>The command is being handed to the simulator.</summary>
    public void StartExecuting() => MoveTo(CommandStatus.Executing, CommandStatus.Accepted);

    /// <summary>
    /// The simulator applied the command and the instance moved to <paramref name="resultingStateVersion"/>.
    /// A successful command changes the instance state, so the new version must be greater than the expected one.
    /// </summary>
    public void Succeed(DateTimeOffset completedAtUtc, int resultingStateVersion)
    {
        var completedAt = RequireCompletionTime(completedAtUtc);
        if (resultingStateVersion <= ExpectedStateVersion)
        {
            throw new InvalidCommandExecutionException(
                "The resulting state version must be greater than the expected state version.");
        }

        MoveTo(CommandStatus.Succeeded, CommandStatus.Executing);
        CompletedAt = completedAt;
        ResultingStateVersion = resultingStateVersion;
    }

    /// <summary>The simulator was called but did not apply the command.</summary>
    public void Fail(string? reasonCode, string? reason, DateTimeOffset completedAtUtc)
    {
        var (code, text) = RequireReason(reasonCode, reason);
        var completedAt = RequireCompletionTime(completedAtUtc);
        MoveTo(CommandStatus.Failed, CommandStatus.Executing);
        Complete(code, text, completedAt);
    }

    /// <summary>A check failed before execution. Allowed from every status before <see cref="CommandStatus.Executing"/>.</summary>
    public void Reject(string? reasonCode, string? reason, DateTimeOffset completedAtUtc)
    {
        var (code, text) = RequireReason(reasonCode, reason);
        var completedAt = RequireCompletionTime(completedAtUtc);
        MoveTo(CommandStatus.Rejected, CommandStatus.Received, CommandStatus.Validated, CommandStatus.Accepted);
        Complete(code, text, completedAt);
    }

    private void MoveTo(CommandStatus target, params CommandStatus[] allowedFrom)
    {
        if (!allowedFrom.Contains(Status))
        {
            throw new InvalidCommandExecutionException($"A command cannot move from {Status} to {target}.");
        }

        Status = target;
    }

    private void Complete(string reasonCode, string reason, DateTimeOffset completedAt)
    {
        ReasonCode = reasonCode;
        Reason = reason;
        CompletedAt = completedAt;
    }

    private DateTimeOffset RequireCompletionTime(DateTimeOffset completedAtUtc)
    {
        var completedAt = RequireUtc(completedAtUtc, nameof(completedAtUtc));
        if (completedAt < ReceivedAt)
        {
            throw new InvalidCommandExecutionException("A command cannot complete before it was received.");
        }

        return completedAt;
    }

    private static (string Code, string Reason) RequireReason(string? reasonCode, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reasonCode) || reasonCode.Length > MaxReasonCodeLength)
        {
            throw new InvalidCommandExecutionException(
                $"Reason code is required and must have at most {MaxReasonCodeLength} characters.");
        }

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new InvalidCommandExecutionException("Reason is required.");
        }

        return (reasonCode.Trim(), trimmed.Length > MaxReasonLength ? trimmed[..MaxReasonLength] : trimmed);
    }

    private static DateTimeOffset RequireUtc(DateTimeOffset value, string paramName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new InvalidCommandExecutionException($"{paramName} must be a UTC timestamp (offset +00:00).");
        }

        return value;
    }
}
