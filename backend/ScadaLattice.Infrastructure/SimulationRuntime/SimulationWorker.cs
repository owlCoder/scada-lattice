
using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Simulators.Lifecycle;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.SimulationRuntime
{
    public sealed class SimulationWorker
    {
        private readonly SimulationRuntime _runtime;
        private readonly double _dtSeconds;
        private readonly TimeSpan _tickInterval;
        private readonly ILogger<SimulationWorker>? _logger;
        private readonly ITelemetryPublisher _publisher;

        private readonly SemaphoreSlim _lifecycleGate = new(1, 1);

        private CancellationTokenSource? _cts;
        private Task? _loopTask;

        public SimulationWorker(
            SimulationRuntime runtime,
            ITelemetryPublisher publisher,
            double dtSeconds = 1.0,
            TimeSpan? tickInterval = null,
            ILogger<SimulationWorker>? logger = null)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));


            if (dtSeconds <= 0 ||
                double.IsNaN(dtSeconds) ||
                double.IsInfinity(dtSeconds) ||
                dtSeconds > TimeSpan.MaxValue.TotalSeconds)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(dtSeconds),
                    "dtSeconds must be a finite positive number within the supported time range.");
            }

            var interval = tickInterval ?? TimeSpan.FromSeconds(1);

            if (interval <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tickInterval),
                    "Tick interval must be positive.");
            }

            _dtSeconds = dtSeconds;
            _tickInterval = interval;
            _logger = logger;
        }

        public async Task StartAsync(
            CancellationToken cancellationToken = default)
        {
            await _lifecycleGate.WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                if (_loopTask is not null && !_loopTask.IsCompleted)
                    return;

                _cts?.Dispose();

                _cts = new CancellationTokenSource();

                var token = _cts.Token;

                _loopTask = LoopAsync(token);

                _logger?.LogInformation(
                    "Simulation worker started.");
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }

        public async Task StopAsync(
            CancellationToken cancellationToken = default)
        {
            await _lifecycleGate.WaitAsync(cancellationToken)
                .ConfigureAwait(false);

            try
            {
                if (_cts is null)
                    return;

                _cts.Cancel();

                var loopTask = _loopTask;

                try
                {
                    if (loopTask is not null)
                    {
                        await loopTask.ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected when the worker is stopped.
                }
                finally
                {
                    _cts.Dispose();
                    _cts = null;
                    _loopTask = null;
                }

                _logger?.LogInformation(
                    "Simulation worker stopped.");
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }


        private async Task LoopAsync(
            CancellationToken cancellationToken)
        {
            try
            {
                using var timer = new PeriodicTimer(_tickInterval);

                while (await timer.WaitForNextTickAsync(cancellationToken)
                    .ConfigureAwait(false))
                {
                    foreach (var (projectId, instanceId)
                             in _runtime.GetTrackedInstanceKeys())
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        try
                        {
                            var output = await _runtime.ExecuteTickAsync(
                                projectId,
                                instanceId,
                                _dtSeconds,
                                cancellationToken).ConfigureAwait(false);

                            if (output is not null)
                            {
                                try
                                {
                                    await _publisher.PublishAsync(
                                        output,
                                        cancellationToken).ConfigureAwait(false);
                                }
                                catch (Exception ex) when (
                                    ex is not OperationCanceledException)
                                {
                                    _logger?.LogError(
                                        ex,
                                        "Publishing telemetry failed for instance {InstanceId}.",
                                        instanceId);
                                }
                            }
                        }
                        catch (OperationCanceledException)
                            when (cancellationToken.IsCancellationRequested)
                        {
                            throw;
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogError(
                                ex,
                                "Unexpected error while executing tick for instance {InstanceId}.",
                                instanceId);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Normal worker shutdown.
            }
            catch (Exception ex)
            {
                _logger?.LogError(
                    ex,
                    "Simulation worker loop terminated unexpectedly.");
            }
        }
    }
}