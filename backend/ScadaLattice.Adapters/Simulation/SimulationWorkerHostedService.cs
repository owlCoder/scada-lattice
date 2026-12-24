using ScadaLattice.Infrastructure.SimulationRuntime;

namespace ScadaLattice.Adapters.Simulation;

/// <summary>
/// Runs the simulation worker for as long as the application runs: it starts with the host and stops,
/// waiting for the current step, when the host shuts down.
/// </summary>
public sealed class SimulationWorkerHostedService : IHostedService
{
    private readonly SimulationWorker _worker;

    public SimulationWorkerHostedService(SimulationWorker worker)
    {
        _worker = worker ?? throw new ArgumentNullException(nameof(worker));
    }

    public Task StartAsync(CancellationToken cancellationToken) => _worker.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => _worker.StopAsync(cancellationToken);
}