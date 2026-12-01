using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;

/// <summary>
/// Process-local idempotency for immutable use-case results and an in-memory project repository.
/// Register one shared instance and use the same store for its unit of work and project repository.
/// Records are retained for the lifetime of this instance; they do not survive a process restart.
/// </summary>
public sealed class InMemoryProjectIdempotencyPort : IProjectIdempotencyPort
{
    private readonly IUnitOfWork _unitOfWork;
    private readonly object _gate = new();
    private readonly Dictionary<ScopeKey, Entry> _entries = new();

    public InMemoryProjectIdempotencyPort(IUnitOfWork unitOfWork)
    {
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<TResult> ExecuteAsync<TResult>(
        string userId,
        ProjectAction action,
        string idempotencyKey,
        string requestFingerprint,
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
        where TResult : notnull
    {
        var normalizedUserId = ExternalUserIdRules.Normalize(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestFingerprint);
        ArgumentNullException.ThrowIfNull(operation);
        cancellationToken.ThrowIfCancellationRequested();

        if (action is not (ProjectAction.Create or ProjectAction.Copy or ProjectAction.Import))
        {
            throw new ArgumentOutOfRangeException(nameof(action), "Only Create, Copy and Import support idempotent execution.");
        }

        var scope = new ScopeKey(normalizedUserId, action, idempotencyKey);
        Entry<TResult> entry;
        bool ownsExecution;

        lock (_gate)
        {
            if (_entries.TryGetValue(scope, out var existing))
            {
                if (!string.Equals(existing.Fingerprint, requestFingerprint, StringComparison.Ordinal))
                {
                    throw new IdempotencyConflictException();
                }

                entry = existing as Entry<TResult>
                    ?? throw new InvalidOperationException("An idempotent operation must use a consistent result type.");
                ownsExecution = false;
            }
            else
            {
                entry = new Entry<TResult>(requestFingerprint);
                _entries.Add(scope, entry);
                ownsExecution = true;
            }
        }

        if (ownsExecution)
        {
            try
            {
                TResult result = default!;
                // This executor owns the transaction; operation must not start a nested unit of work.
                await _unitOfWork.ExecuteAsync(async transactionToken =>
                {
                    result = await operation(transactionToken).ConfigureAwait(false);
                    if (result is null)
                    {
                        throw new InvalidOperationException("An idempotent operation must return a non-null result.");
                    }
                }, cancellationToken).ConfigureAwait(false);

                entry.Completion.SetResult(result);
            }
            catch (OperationCanceledException exception)
            {
                RemoveFailedEntry(scope, entry);
                entry.Completion.SetCanceled(exception.CancellationToken);
            }
            catch (Exception exception)
            {
                RemoveFailedEntry(scope, entry);
                entry.Completion.SetException(exception);
            }
        }

        // Cancelling a waiting duplicate does not cancel the execution owned by another caller.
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

    private readonly record struct ScopeKey(string UserId, ProjectAction Action, string IdempotencyKey);

    private abstract class Entry(string fingerprint)
    {
        public string Fingerprint { get; } = fingerprint;
    }

    private sealed class Entry<TResult>(string fingerprint) : Entry(fingerprint)
        where TResult : notnull
    {
        public TaskCompletionSource<TResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
