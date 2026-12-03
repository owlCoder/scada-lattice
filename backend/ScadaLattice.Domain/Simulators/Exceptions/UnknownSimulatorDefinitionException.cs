namespace ScadaLattice.Domain.Simulators;

/// <summary>No simulator with this definition id is available. Nothing was written.</summary>
public sealed class UnknownSimulatorDefinitionException : SimulatorException
{
    public const string ErrorCode = "UNKNOWN_SIMULATOR_DEFINITION";

    public UnknownSimulatorDefinitionException()
        : base(ErrorCode, "The simulator definition is not available.")
    {
    }
}
