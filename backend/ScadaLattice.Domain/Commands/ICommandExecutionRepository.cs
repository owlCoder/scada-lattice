namespace ScadaLattice.Domain.Commands;

/// <summary>
/// Port for storing command executions, the history the GUI and the audit link to. Only completed executions are
/// stored; a completed execution can no longer change, so stored objects are never modified. Every query is limited to
/// one project and one instance, so an execution of another project behaves as if it did not exist. An empty
/// identifier in a query fails with <see cref="InvalidCommandQueryException"/>, whose field names the argument.
/// </summary>
public interface ICommandExecutionRepository
{
    /// <summary>
    /// Stores a completed execution. An execution that is not completed fails with
    /// <see cref="InvalidCommandExecutionException"/>; a repeated id fails with
    /// <see cref="DuplicateCommandExecutionException"/>. Either way nothing is written.
    /// </summary>
    Task AddAsync(CommandExecution execution, CancellationToken cancellationToken = default);

    /// <summary>The execution, or null when it does not exist in this project and instance.</summary>
    Task<CommandExecution?> GetAsync(
        Guid projectId,
        Guid instanceId,
        Guid executionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// One page of the instance's executions, newest first by <see cref="CommandExecution.ReceivedAt"/>, then by id.
    /// A page outside <see cref="CommandExecutionPage"/> limits fails with <see cref="InvalidCommandQueryException"/>.
    /// </summary>
    Task<CommandExecutionPage> ListAsync(
        Guid projectId,
        Guid instanceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}
