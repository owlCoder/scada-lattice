namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// Base type for simulator registration failures. Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP.
/// </summary>
public abstract class SimulatorException : Exception
{
    protected SimulatorException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
