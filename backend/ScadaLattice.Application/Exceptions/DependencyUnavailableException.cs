namespace ScadaLattice.Application.Exceptions;

/// <summary>
/// A service required to complete the operation is unavailable.
/// </summary>
public sealed class DependencyUnavailableException : Exception
{
    public const string ErrorCode = "DEPENDENCY_UNAVAILABLE";

    public DependencyUnavailableException()
        : base("A service required to complete the operation is unavailable.")
    {
    }

    public string Code => ErrorCode;
}
