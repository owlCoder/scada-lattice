namespace ScadaLattice.Domain.Simulators;

/// <summary>The project has no instance with this id. An instance of another project is reported the same way.</summary>
public sealed class SimulatorInstanceNotFoundException : SimulatorException
{
    public const string ErrorCode = "INSTANCE_NOT_FOUND";

    public SimulatorInstanceNotFoundException(Guid instanceId)
        : base(ErrorCode, "The simulator instance was not found.")
    {
        InstanceId = instanceId;
    }

    public Guid InstanceId { get; }
}