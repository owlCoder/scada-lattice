namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// A registration request has a missing or unacceptable value. <see cref="Field"/> names it, for example
/// <c>name</c> or <c>parameters.capacityM3</c>. The message never repeats the submitted value.
/// </summary>
public sealed class InvalidInstanceException : SimulatorException
{
    public const string ErrorCode = "INSTANCE_INVALID";

    public InvalidInstanceException(string field, string message)
        : base(ErrorCode, message)
    {
        Field = field;
    }

    public string Field { get; }
}
