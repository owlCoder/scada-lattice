using ScadaLattice.Domain.Commands;

namespace ScadaLattice.Infrastructure.Commands;

/// <summary>
/// Process-local command history for Development and tests. Only completed executions are stored, and a completed
/// execution can no longer change, so stored objects are returned as they are. Every read and write runs under one lock.
/// </summary>
public sealed class InMemoryCommandExecutionRepository : ICommandExecutionRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, CommandExecution> _executions = new();

    public Task AddAsync(CommandExecution execution, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(execution);
        cancellationToken.ThrowIfCancellationRequested();

        if (!execution.IsCompleted)
        {
            throw new InvalidCommandExecutionException("Only a completed command execution can be stored.");
        }

        lock (_gate)
        {
            if (!_executions.TryAdd(execution.Id, execution))
            {
                throw new DuplicateCommandExecutionException(execution.Id);
            }
        }

        return Task.CompletedTask;
    }

    public Task<CommandExecution?> GetAsync(
        Guid projectId,
        Guid instanceId,
        Guid executionId,
        CancellationToken cancellationToken = default)
    {
        RequireId(projectId, "projectId");
        RequireId(instanceId, "instanceId");
        RequireId(executionId, "executionId");
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var found = _executions.TryGetValue(executionId, out var execution)
                && execution.ProjectId == projectId
                && execution.InstanceId == instanceId;
            return Task.FromResult(found ? execution : null);
        }
    }

    public Task<CommandExecutionPage> ListAsync(
        Guid projectId,
        Guid instanceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        RequireId(projectId, "projectId");
        RequireId(instanceId, "instanceId");
        CommandExecutionPage.RequireValid(page, pageSize);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var matching = _executions.Values
                .Where(execution => execution.ProjectId == projectId && execution.InstanceId == instanceId)
                .OrderByDescending(execution => execution.ReceivedAt)
                .ThenBy(execution => execution.Id)
                .ToList();
            // Computed as long: a very large page number must give an empty page, not wrap around to the first one.
            var skip = (long)(page - 1) * pageSize;
            var items = skip >= matching.Count
                ? new List<CommandExecution>().AsReadOnly()
                : matching.Skip((int)skip).Take(pageSize).ToList().AsReadOnly();
            return Task.FromResult(new CommandExecutionPage(items, page, pageSize, matching.Count));
        }
    }

    private static void RequireId(Guid id, string field)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidCommandQueryException(field, "Identifier is required.");
        }
    }
}
