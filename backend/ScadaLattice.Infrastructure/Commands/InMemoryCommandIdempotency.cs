using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.Commands;

/// <summary>
/// Process-local idempotency for commands, for Development and tests. Saved results live as long as this instance and
/// do not survive a restart. Register one shared instance.
/// </summary>
/// <remarks>
/// Unlike the SC-01 port, the operation does not run inside a project unit of work: a command changes a simulator
/// instance, not the project configuration, and a run that throws may already have recorded a rejected execution on
/// purpose (an unavailable simulator). A durable implementation must save the result together with the execution
/// record, so a restart between the two cannot run a command twice.
/// </remarks>
public sealed class InMemoryCommandIdempotency : ICommandIdempotencyPort
{
    private readonly object _gate = new();
    private readonly Dictionary<ScopeKey, Entry> _entries = new();

    public async Task<ExecuteSimulatorCommandResult> ExecuteAsync(
        string userId,
        Guid projectId,
        Guid instanceId,
        string idempotencyKey,
        string requestFingerprint,
        Func<CancellationToken, Task<ExecuteSimulatorCommandResult>> operation,
        CancellationToken cancellationToken = default)
    {
        var normalizedUserId = ExternalUserIdRules.Normalize(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestFingerprint);
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        var scope = new ScopeKey(normalizedUserId, projectId, instanceId, idempotencyKey);
        Entry entry;
        bool ownsExecution;

        lock (_gate)
        {
            if (_entries.TryGetValue(scope, out var existing))
            {
                if (!string.Equals(existing.Fingerprint, requestFingerprint, StringComparison.Ordinal))
                {
                    throw new IdempotencyConflictException();
                }

                entry = existing;
                ownsExecution = false;
            }
            else
            {
                entry = new Entry(requestFingerprint);
                _entries.Add(scope, entry);
                ownsExecution = true;
            }
        }

        if (ownsExecution)
        {
            try
            {
                var result = await operation(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidOperationException("An idempotent command must return a result.");
                entry.Completion.SetResult(result);
            }
            catch (OperationCanceledException exception)
            {
                RemoveFailedEntry(scope, entry);
                entry.Completion.SetCanceled(exception.CancellationToken);
            }
            catch (Exception exception)
            {
                // Nothing is saved for a run that throws, so the key stays free for a retry.
                RemoveFailedEntry(scope, entry);
                entry.Completion.SetException(exception);
            }
        }

        // Cancelling a waiting duplicate does not cancel the run owned by another caller.
        return await entry.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private void RemoveFailedEntry(ScopeKey scope, Entry entry)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(scope, out var current) && ReferenceEquals(current, entry))
            {
                _entries.Remove(scope);
            }
        }
    }

    private readonly record struct ScopeKey(string UserId, Guid ProjectId, Guid InstanceId, string IdempotencyKey);

    private sealed class Entry(string fingerprint)
    {
        public string Fingerprint { get; } = fingerprint;

        public TaskCompletionSource<ExecuteSimulatorCommandResult> Completion { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
