namespace ScadaLattice.Domain.Project;

/// <summary>
/// The owner already has a project with this name. Nothing was written.
/// </summary>
public sealed class DuplicateProjectNameException : ProjectException
{
    public const string ErrorCode = "DUPLICATE_PROJECT_NAME";

    public DuplicateProjectNameException(string ownerId, string name)
        : base(ErrorCode, $"Owner '{ownerId}' already has a project named '{name}'.")
    {
        OwnerId = ownerId;
        Name = name;
    }

    public string OwnerId { get; }

    public string Name { get; }
}
