namespace ScadaLattice.Domain.Simulators;

public sealed class StateVersionConflictException : SimulatorException
{
    public const string ErrorCode = "STATE_VERSION_CONFLICT";

    public StateVersionConflictException(
        int expectedStateVersion,
        int actualStateVersion)
        : base(ErrorCode, "The simulator instance state has changed.")
    {
        ExpectedStateVersion = expectedStateVersion;
        ActualStateVersion = actualStateVersion;
    }

    public int ExpectedStateVersion { get; }

    public int ActualStateVersion { get; }
}
