using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Infrastructure.Commands.Development;

/// <summary>
/// Holds live demonstration models in one process. A simulation step follows an applied command.
/// Reading state or tag samples never advances the model.
/// </summary>
public sealed class DevelopmentCommandRuntime(ISimulatorInstanceRepository registrations,
    ILogger<DevelopmentCommandRuntime> logger)
    : IInstanceCommandGateway, ICommandTargetReader, ICurrentTagValues
{
    private readonly ConcurrentDictionary<(Guid ProjectId, Guid InstanceId), LiveInstance> _instances = new();

    public void Attach(SimulatorInstance instance, SimulatorManifest manifest, ISimulatorModel model)
    {
        if (!_instances.TryAdd((instance.ProjectId, instance.Id), new LiveInstance(instance, manifest, model, logger)))
        {
            throw new InvalidOperationException("The simulator instance is already attached.");
        }
    }

    public async Task<InstanceRuntimeState> GetStateAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_instances.TryGetValue((projectId, instanceId), out var instance))
        {
            var registered = await registrations.GetAsync(projectId, instanceId, cancellationToken)
                ?? throw new DependencyUnavailableException();
            return new InstanceRuntimeState(registered.State, registered.StateVersion);
        }

        lock (instance.Sync)
        {
            return new InstanceRuntimeState(InstanceState.Running, instance.Version);
        }
    }

    public async Task<InstanceCommandOutcome> ExecuteAsync(
        Guid projectId, Guid instanceId, string commandId, IReadOnlyDictionary<string, SimulatorValue> args,
        int expectedStateVersion, CancellationToken cancellationToken)
    {
        if (!_instances.TryGetValue((projectId, instanceId), out var instance))
        {
            var registered = await registrations.GetAsync(projectId, instanceId, cancellationToken)
                ?? throw new DependencyUnavailableException();
            return InstanceCommandOutcome.StateConflict(registered.State, registered.StateVersion);
        }

        lock (instance.Sync)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (instance.Version != expectedStateVersion)
            {
                return InstanceCommandOutcome.VersionConflict(InstanceState.Running, instance.Version);
            }

            var nextVersion = checked(instance.Version + 1);
            var outcome = instance.Model.HandleCommand(commandId, args);
            if (!outcome.Accepted)
            {
                return InstanceCommandOutcome.RejectedByModel(
                    InstanceState.Running, instance.Version, outcome.Reason ?? "The simulator refused the command.");
            }

            instance.Version = nextVersion;
            // Keep a failed sample refresh separate from the command outcome. The version has already advanced.
            instance.RefreshSamples();
            return InstanceCommandOutcome.Applied(InstanceState.Running, instance.Version);
        }
    }

    public Task<IReadOnlyList<CommandTargetSnapshot>> ListAsync(Guid projectId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<CommandTargetSnapshot> targets = _instances
            .Where(pair => pair.Key.ProjectId == projectId)
            .Select(pair => pair.Value.ReadTarget())
            .OrderBy(target => target.Name, StringComparer.Ordinal)
            .ThenBy(target => target.InstanceId)
            .ToArray();
        return Task.FromResult(targets);
    }

    public Task<IReadOnlyDictionary<string, CurrentTagValue>> GetAsync(
        Guid projectId, Guid instanceId, IReadOnlyCollection<string> tagKeys, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = Find(projectId, instanceId).ReadTarget();
        IReadOnlyDictionary<string, CurrentTagValue> result = snapshot.Samples
            .Where(sample => tagKeys.Contains(sample.TagId, StringComparer.Ordinal))
            .ToDictionary(sample => sample.TagId, sample => ToCurrentValue(sample.Value), StringComparer.Ordinal);
        return Task.FromResult(result);
    }

    private LiveInstance Find(Guid projectId, Guid instanceId) =>
        _instances.TryGetValue((projectId, instanceId), out var instance)
            ? instance : throw new DependencyUnavailableException();

    private static CurrentTagValue ToCurrentValue(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Boolean => new CurrentTagValue(TagValue.Boolean(value.AsBoolean()), TagQuality.Good),
        SimulatorValueType.Integer => new CurrentTagValue(TagValue.Integer(value.AsInteger()), TagQuality.Good),
        SimulatorValueType.Float => new CurrentTagValue(TagValue.Float(value.AsFloat()), TagQuality.Good),
        _ => new CurrentTagValue(null, TagQuality.Bad)
    };

    private sealed class LiveInstance(SimulatorInstance instance, SimulatorManifest manifest, ISimulatorModel model,
        ILogger logger)
    {
        public object Sync { get; } = new();
        public int Version { get; set; } = instance.StateVersion;
        public ISimulatorModel Model { get; } = model;
        private IReadOnlyList<TagSample> _samples = TakeSamples(model);

        public void RefreshSamples()
        {
            try
            {
                _samples = TakeSamples(Model);
            }
            catch (Exception exception)
            {
                // A missing reading makes tag-based interlocks unverifiable on the next command.
                _samples = [];
                logger.LogError(exception, "Could not read demonstration simulator {InstanceId} after a command.", instance.Id);
            }
        }

        public CommandTargetSnapshot ReadTarget()
        {
            lock (Sync)
            {
                return new CommandTargetSnapshot(instance.Id, instance.Name, InstanceState.Running, Version,
                    manifest.Commands, _samples);
            }
        }

        private static IReadOnlyList<TagSample> TakeSamples(ISimulatorModel model) =>
            Array.AsReadOnly(model.Step(1).ToArray());
    }
}
