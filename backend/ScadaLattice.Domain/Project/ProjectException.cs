namespace ScadaLattice.Domain.Project;

/// <summary>
/// Base type for project-model failures. Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP.
/// </summary>
public abstract class ProjectException : Exception
{
    protected ProjectException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
