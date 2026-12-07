namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// Base type for dataset failures (SC-11). Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP. Messages do not contain submitted values.
/// </summary>
public abstract class DatasetException : Exception
{
    protected DatasetException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}