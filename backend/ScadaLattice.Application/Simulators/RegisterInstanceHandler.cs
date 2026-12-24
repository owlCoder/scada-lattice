using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Registers a simulator instance in a project (SC-02). Every check runs before the first write, and the
/// writes share one unit of work, so a rejected request leaves no trace.
/// </summary>
public sealed class RegisterInstanceHandler
{
    public const string SupportedSchemaVersion = "1.0";

    private readonly ISimulatorCatalog _catalog;
    private readonly ISimulatorInstanceRepository _instances;
    private readonly IProjectLookup _projects;
    private readonly IUnitOfWork _unitOfWork;
    private readonly TimeProvider _timeProvider;
    private readonly SimulatorTagRegistrar _tags;

    public RegisterInstanceHandler(
        ISimulatorCatalog catalog,
        ISimulatorInstanceRepository instances,
        IProjectLookup projects,
        IUnitOfWork unitOfWork,
        TimeProvider timeProvider,
        SimulatorTagRegistrar tags)
    {
        _catalog = catalog;
        _instances = instances;
        _projects = projects;
        _unitOfWork = unitOfWork;
        _timeProvider = timeProvider;
        _tags = tags;
    }

    public async Task<RegisterInstanceResult> HandleAsync(
        RegisterInstanceCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        // 1. Schema version (ARH-06).
        if (!string.Equals(command.SchemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
        {
            throw new UnsupportedSimulatorSchemaVersionException(SupportedSchemaVersion);
        }

        // 2. The project must exist.
        var configVersion = await _projects
            .GetConfigVersionAsync(command.ProjectId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new ProjectNotFoundException(command.ProjectId);

        // 3. The simulator must be available.
        var factory = _catalog.Find(command.DefinitionId)
            ?? throw new UnknownSimulatorDefinitionException();

        // Its manifest tags must fit the tag model (SC-04), so a bad manifest fails before the first write.
        SimulatorTagRegistrar.Validate(factory.Manifest.Tags);

        // 4. Name and parameters must be acceptable.
        var parameters = InstanceParameterRules.Require(factory, command.Parameters);
        var instance = SimulatorInstance.CreateReady(
            Guid.NewGuid(),
            command.ProjectId,
            factory.Manifest.DefinitionId,
            command.Name,
            parameters);

        // 5. Only now write, all or nothing.
        var newConfigVersion = configVersion;
        await _unitOfWork.ExecuteAsync(
            async token =>
            {
                if (await _instances.ExistsByNameAsync(instance.ProjectId, instance.Name, token).ConfigureAwait(false))
                {
                    throw new DuplicateInstanceNameException(instance.ProjectId);
                }

                newConfigVersion = await _projects
                    .RecordConfigurationChangeAsync(
                        instance.ProjectId,
                        configVersion,
                        command.RequestedBy,
                        _timeProvider.GetUtcNow(),
                        token)
                    .ConfigureAwait(false);

                // Tags and the instance are written in the same unit of work, so a failure removes both.
                await _tags.RegisterAsync(instance.ProjectId, instance.Id, factory.Manifest.Tags, token).ConfigureAwait(false);
                await _instances.AddAsync(instance, token).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false);

        return new RegisterInstanceResult(
            instance.Id,
            instance.State,
            instance.StateVersion,
            newConfigVersion,
            factory.Manifest.Tags);
    }
}