namespace ScadaLattice.Domain.Simulators;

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