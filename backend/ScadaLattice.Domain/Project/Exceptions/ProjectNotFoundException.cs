namespace ScadaLattice.Domain.Project;

public sealed class ProjectNotFoundException : ProjectException
{
    public const string ErrorCode = "PROJECT_NOT_FOUND";

    public ProjectNotFoundException(Guid projectId)
        : base(ErrorCode, $"Project {projectId} was not found.")
    {
        ProjectId = projectId;
    }

    public Guid ProjectId { get; }
}
