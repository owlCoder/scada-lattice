using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Concurrent;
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

        public SimulationRuntime(IEnumerable<ISimulatorModelFactory> factories)
        {
            ArgumentNullException.ThrowIfNull(factories);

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

        public async Task ApplyAsync(
            SimulatorInstance updated,
            LifecycleOperation operation,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(updated);

            var execution = GetOrCreate(updated.ProjectId, updated.Id);

            await execution.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ApplyCore(execution, updated, operation);
            }
            finally
            {
                execution.Gate.Release();
            }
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

        public async Task<bool> ExecuteTickAsync(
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
                return false;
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
                    return false;
                }

                try
                {
                    var elapsed = TimeSpan.FromSeconds(dtSeconds);

                    execution.Model.Step(dtSeconds);

                    execution.SimulatedTime += elapsed;

                    if (execution.LatestInstance is
                        { State: InstanceState.Running } current)
                    {
                        execution.LatestInstance =
                            current.AdvanceTime(elapsed);
                    }

                    return true;
                }
                catch (Exception)
                {
                    execution.HasFaulted = true;
                    execution.IsTickingEnabled = false;

                    if (execution.LatestInstance is
                        { State: InstanceState.Running } current)
                    {
                        execution.LatestInstance =
                            current.MarkError(current.StateVersion);
                    }

                    return false;
                }
            }
            finally
            {
                execution.Gate.Release();
            }
        }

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
