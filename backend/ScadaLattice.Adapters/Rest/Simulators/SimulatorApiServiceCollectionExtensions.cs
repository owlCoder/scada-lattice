using ScadaLattice.Application.Simulators;
using ScadaLattice.Simulators.Conveyor;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.Adapters.Rest.Simulators;

public static class SimulatorApiServiceCollectionExtensions
{
    /// <summary>
    /// Registers what <see cref="SimulatorsController"/> needs: the available simulators and the SC-02 use cases.
    /// The stores are registered separately (<c>AddInMemoryTagRegistry</c>, <c>AddInMemorySimulatorRegistry</c>).
    /// A new simulator is added here with one line, without any change to the use cases (ARH-03).
    /// </summary>
    public static IServiceCollection AddSimulatorApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ISimulatorModelFactory, TankModelFactory>();
        services.AddSingleton<ISimulatorModelFactory, ConveyorModelFactory>();
        services.AddScoped<SimulatorAccess>();
        services.AddScoped<SimulatorAudit>();
        services.AddScoped<AuditedRegisterInstanceHandler>();
        services.AddScoped<AuditedRemoveInstanceHandler>();
        services.AddScoped<RegisterInstanceHandler>();
        services.AddScoped<ListInstancesHandler>();
        services.AddScoped<RemoveInstanceHandler>();
        return services;
    }
}