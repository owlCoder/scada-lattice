using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.SimulationRuntime
{
    public sealed class SimulationRuntime : ISimulationRuntime
    {
        private readonly ConcurrentDictionary<(Guid ProjectId, Guid InstanceId), InstanceExecution> _executions = new();
        private readonly IReadOnlyDictionary<string, ISimulatorModelFactory> _factoriesByDefinitionId;
        private readonly ILifecycleInstanceStore _store;
        private readonly ILifecycleAuditPort _audit;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<SimulationRuntime> _logger;

        public SimulationRuntime(
            IEnumerable<ISimulatorModelFactory> factories,
            ILifecycleInstanceStore store,
            ILifecycleAuditPort audit,
            TimeProvider timeProvider,
            ILogger<SimulationRuntime> logger)
        {
            ArgumentNullException.ThrowIfNull(factories);
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
            _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
            _factoriesByDefinitionId = factories.ToDictionary(
                f => f.Manifest.DefinitionId,
                f => f,
                StringComparer.OrdinalIgnoreCase);
        }

        internal IReadOnlyCollection<(Guid ProjectId, Guid InstanceId)> GetTrackedInstanceKeys()
            => _executions.Keys.ToArray();

        public async Task<T> RunExclusiveAsync<T>(
            Guid projectId,
            Guid instanceId,
            Func<CancellationToken, Task<T>> work,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            var execution = GetOrCreate(projectId, instanceId);
            await execution.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await work(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                execution.Gate.Release();
            }
        }

        public void ApplyUnderLock(
            SimulatorInstance updated,
            LifecycleOperation operation)
        {
            ArgumentNullException.ThrowIfNull(updated);

            var key = (updated.ProjectId, updated.Id);

            if (!_executions.TryGetValue(key, out var execution))
            {
                throw new DependencyUnavailableException();
            }

            ApplyCore(execution, updated, operation);
        }


        private void ApplyCore(
            InstanceExecution execution,
            SimulatorInstance updated,
            LifecycleOperation operation)
        {
            try
            {
                switch (operation)
                {
                    case LifecycleOperation.Start:
                        execution.Model ??= CreateModel(updated);
                        execution.LatestInstance = updated;
                        execution.SimulatedTime = updated.SimulatedAt;
                        execution.HasFaulted = false;
                        execution.IsTickingEnabled = true;
                        break;

                    case LifecycleOperation.Pause:
                        execution.IsTickingEnabled = false;
                        execution.LatestInstance = updated;
                        execution.SimulatedTime = updated.SimulatedAt;
                        break;

                    case LifecycleOperation.Resume:
                        execution.Model ??= CreateModel(updated);
                        execution.LatestInstance = updated;
                        execution.SimulatedTime = updated.SimulatedAt;
                        execution.HasFaulted = false;
                        execution.IsTickingEnabled = true;
                        break;

                    case LifecycleOperation.Stop:
                        execution.IsTickingEnabled = false;
                        execution.LatestInstance = updated;
                        execution.SimulatedTime = updated.SimulatedAt;
                        break;

                    case LifecycleOperation.Reset:
                        var newModel = CreateModel(updated);
                        execution.Model = newModel;
                        execution.LatestInstance = updated;
                        execution.SimulatedTime = TimeSpan.Zero;
                        execution.HasFaulted = false;
                        execution.IsTickingEnabled = false;
                        break;

                    default:
                        throw new ArgumentOutOfRangeException(
                            nameof(operation),
                            operation,
                            "Unsupported lifecycle operation.");
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                throw;
            }
            catch (Exception) 
            {
                throw new DependencyUnavailableException();
            }
        }


        public async Task<SimulationStepOutput?> ExecuteTickAsync(
            Guid projectId,
            Guid instanceId,
            double dtSeconds,
            CancellationToken cancellationToken = default)
        {
            if (dtSeconds <= 0 ||
                double.IsNaN(dtSeconds) ||
                double.IsInfinity(dtSeconds) ||
                dtSeconds > TimeSpan.MaxValue.TotalSeconds)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(dtSeconds),
                    "dtSeconds must be a finite positive number within the supported time range.");
            }

            if (!_executions.TryGetValue(
                (projectId, instanceId),
                out var execution))
            {
                return null;
            }

            await execution.Gate.WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!execution.IsTickingEnabled ||
                    execution.HasFaulted ||
                    execution.Model is null)
                {
                    return null;
                }

                var current = await _store.GetAsync(
                    projectId,
                    instanceId,
                    CancellationToken.None).ConfigureAwait(false);

                if (current is not { State: InstanceState.Running })
                    return null;

                var elapsed = TimeSpan.FromSeconds(dtSeconds);

                IReadOnlyList<TagSample> samples;

                try
                {
                    samples = execution.Model.Step(dtSeconds);
                }
                catch (Exception modelFault)
                {
                    execution.HasFaulted = true;
                    execution.IsTickingEnabled = false;

                    _logger.LogError(
                        modelFault,
                        "Simulation model step failed. ProjectId: {ProjectId}, InstanceId: {InstanceId}",
                        projectId,
                        instanceId);

                    var failed = current.MarkError(current.StateVersion);

                    if (await _store.TryUpdateAsync(
                        failed,
                        current.StateVersion,
                        CancellationToken.None).ConfigureAwait(false))
                    {
                        execution.LatestInstance = failed;

                        // Only a stored state change is audited: Running -> Error.
                        await WriteModelFaultAuditAsync(current, failed).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogWarning(
                            "Instance could not be marked as Error after a model fault. " +
                            "ProjectId: {ProjectId}, InstanceId: {InstanceId}, StateVersion: {StateVersion}",
                            projectId,
                            instanceId,
                            current.StateVersion);
                    }

                    return null;
                }

                var advanced = current.AdvanceTime(elapsed);

                if (!await _store.TryUpdateAsync(
                    advanced,
                    current.StateVersion,
                    CancellationToken.None).ConfigureAwait(false))
                {
                    execution.IsTickingEnabled = false;

                    _logger.LogWarning(
                        "Simulation tick stopped because instance state update failed. " +
                        "ProjectId: {ProjectId}, InstanceId: {InstanceId}, " +
                        "StateVersion: {StateVersion}",
                        projectId,
                        instanceId,
                        current.StateVersion);

                    return null;
                }

                execution.LatestInstance = advanced;
                execution.SimulatedTime = advanced.SimulatedAt;

                execution.Sequence++;

                return new SimulationStepOutput(
                    projectId,
                    instanceId,
                    execution.Sequence,
                    advanced.SimulatedAt,
                    samples);
            }
            finally
            {
                execution.Gate.Release();
            }
        }


        /// <summary>
        /// Records the Running -> Error transition caused by a model fault. The event has no actor
        /// (the system raised it), no request correlation (a tick has no HTTP request) and only the
        /// reason code: the exception text never reaches the audit. An audit failure is logged and
        /// does not stop the worker; the instance is already stored as Error.
        /// </summary>
        private async Task WriteModelFaultAuditAsync(SimulatorInstance previous, SimulatorInstance failed)
        {
            try
            {
                await _audit.WriteAsync(
                    new LifecycleAuditEvent(
                        EventId: Guid.NewGuid(),
                        OccurredAt: _timeProvider.GetUtcNow(),
                        ActorId: null,
                        ProjectId: failed.ProjectId,
                        InstanceId: failed.Id,
                        Action: LifecycleAuditActions.Error,
                        Outcome: LifecycleAuditOutcomes.Failed,
                        Reason: LifecycleAuditReasons.ModelFault,
                        CorrelationId: Guid.NewGuid().ToString("N"),
                        PreviousState: StateName(previous.State),
                        NewState: StateName(failed.State),
                        PreviousStateVersion: previous.StateVersion,
                        NewStateVersion: failed.StateVersion),
                    CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception auditFailure)
            {
                _logger.LogError(
                    auditFailure,
                    "Audit of a model fault failed. ProjectId: {ProjectId}, InstanceId: {InstanceId}",
                    failed.ProjectId,
                    failed.Id);
            }
        }

        /// <summary>State names as the REST contract and the lifecycle audit show them, e.g. RUNNING.</summary>
        private static string StateName(InstanceState state) => state.ToString().ToUpperInvariant();

        private InstanceExecution GetOrCreate(Guid projectId, Guid instanceId)
            => _executions.GetOrAdd((projectId, instanceId), key => new InstanceExecution(key.ProjectId, key.InstanceId));

        private ISimulatorModel CreateModel(SimulatorInstance instance)
        {
            if (!_factoriesByDefinitionId.TryGetValue(instance.DefinitionId, out var factory))
                throw new InvalidOperationException($"No simulator model factory registered for definition '{instance.DefinitionId}'.");

            return factory.Create(instance.Parameters);
        }
    }
}
