namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Base type for tag-model failures. Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP. Messages do not contain submitted values.
/// </summary>
public abstract class TagException : Exception
{
    protected TagException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
