using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Removes a simulator instance from a project together with its tags (SC-02). The checks run before the first
/// write, and the writes share one unit of work, so a failed removal leaves the instance and its tags in place.
/// </summary>
public sealed class RemoveInstanceHandler
{
    private readonly ISimulatorInstanceRepository _instances;
    private readonly ITagRegistry _tags;
    private readonly IProjectLookup _projects;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;

    public RemoveInstanceHandler(
        ISimulatorInstanceRepository instances,
        ITagRegistry tags,
        IProjectLookup projects,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider)
    {
        _instances = instances;
        _tags = tags;
        _projects = projects;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
    }

    public async Task<RemoveInstanceResult> HandleAsync(
        RemoveInstanceCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. The project must exist.
        var configVersion = await _projects
            .GetConfigVersionAsync(command.ProjectId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new ProjectNotFoundException(command.ProjectId);

        // 2. The instance must belong to that project.
        var instance = await _instances
            .GetAsync(command.ProjectId, command.InstanceId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new SimulatorInstanceNotFoundException(command.InstanceId);

        // 3. Only now write, all or nothing.
        var newConfigVersion = configVersion;
        var removedTagCount = 0;
        await _unitOfWork.ExecuteAsync(
            async token =>
            {
                newConfigVersion = await _projects
                    .RecordConfigurationChangeAsync(
                        instance.ProjectId,
                        configVersion,
                        command.RequestedBy,
                        _timeProvider.GetUtcNow(),
                        token)
                    .ConfigureAwait(false);

                removedTagCount = await _tags
                    .RemoveSourceAsync(instance.ProjectId, instance.Id, token)
                    .ConfigureAwait(false);

                if (!await _instances.RemoveAsync(instance.ProjectId, instance.Id, token).ConfigureAwait(false))
                {
                    // Someone else removed it after the check above; the unit of work puts the tags back.
                    throw new SimulatorInstanceNotFoundException(instance.Id);
                }
            },
            cancellationToken).ConfigureAwait(false);

        return new RemoveInstanceResult(instance.Id, newConfigVersion, removedTagCount);
    }
}