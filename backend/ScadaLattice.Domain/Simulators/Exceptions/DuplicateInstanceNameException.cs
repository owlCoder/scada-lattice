namespace ScadaLattice.Domain.Simulators;

/// <summary>The project already has an instance with this name. Nothing was written.</summary>
public sealed class DuplicateInstanceNameException : SimulatorException
{
    public const string ErrorCode = "DUPLICATE_INSTANCE_NAME";

    public DuplicateInstanceNameException(Guid projectId)
        : base(ErrorCode, "The project already has an instance with this name.")
    {
        ProjectId = projectId;
    }

    public Guid ProjectId { get; }
}
