namespace ScadaLattice.Domain.Simulators;

public sealed class InvalidStateTransitionException : SimulatorException
{
    public const string ErrorCode = "STATE_CONFLICT";

    public InvalidStateTransitionException(InstanceState state, string operation)
        : base(ErrorCode, $"Operation '{operation}' is not allowed in state '{state}'.")
    {
        State = state;
        Operation = operation;
    }

    public InstanceState State { get; }

    public string Operation { get; }
}
