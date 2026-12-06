using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Reads the command history of an instance for the GUI (specification 8: rejected and successful operations are
/// clearly distinguished). Every project member may read it; anyone else gets 404, so another project's instances and
/// executions are never revealed.
/// </summary>
public sealed class GetCommandExecutionsHandler
{
    private readonly ICurrentUser _currentUser;
    private readonly ICommandAuthorizationPort _authorization;
    private readonly ISimulatorInstanceRepository _instances;
    private readonly ICommandExecutionRepository _executions;

    public GetCommandExecutionsHandler(
        ICurrentUser currentUser,
        ICommandAuthorizationPort authorization,
        ISimulatorInstanceRepository instances,
        ICommandExecutionRepository executions)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _executions = executions ?? throw new ArgumentNullException(nameof(executions));
    }

    public async Task<CommandExecutionPageResult> ListAsync(
        GetCommandExecutionsQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        CommandExecutionPage.RequireValid(query.Page, query.PageSize);
        await RequireVisibleInstanceAsync(query.ProjectId, query.InstanceId, cancellationToken);

        var page = await _executions.ListAsync(query.ProjectId, query.InstanceId, query.Page, query.PageSize, cancellationToken);
        var items = page.Items.Select(CommandExecutionSummary.From).ToList().AsReadOnly();
        return new CommandExecutionPageResult(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<CommandExecutionSummary> GetAsync(
        GetCommandExecutionQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        await RequireVisibleInstanceAsync(query.ProjectId, query.InstanceId, cancellationToken);

        var execution = query.ExecutionId == Guid.Empty
            ? null
            : await _executions.GetAsync(query.ProjectId, query.InstanceId, query.ExecutionId, cancellationToken);
        return execution is null
            ? throw new CommandExecutionNotFoundException()
            : CommandExecutionSummary.From(execution);
    }

    private async Task RequireVisibleInstanceAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        if (!await _authorization.CanViewAsync(userId, projectId, cancellationToken))
        {
            throw new CommandInstanceNotFoundException();
        }

        var instance = projectId == Guid.Empty || instanceId == Guid.Empty
            ? null
            : await _instances.GetAsync(projectId, instanceId, cancellationToken);
        if (instance is null)
        {
            throw new CommandInstanceNotFoundException();
        }
    }
}
