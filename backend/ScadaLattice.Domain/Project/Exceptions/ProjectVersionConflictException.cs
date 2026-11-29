namespace ScadaLattice.Domain.Project;

/// <summary>
/// The caller expected a configuration version that is not the current one. Nothing was written.
/// The API layer maps this to HTTP 409.
/// </summary>
public sealed class ProjectVersionConflictException : ProjectException
{
    public const string ErrorCode = "PROJECT_VERSION_CONFLICT";

    public ProjectVersionConflictException(Guid projectId, int expectedConfigVersion, int actualConfigVersion)
        : base(
            ErrorCode,
            $"Project {projectId} configuration version conflict: expected {expectedConfigVersion}, actual {actualConfigVersion}.")
    {
        ProjectId = projectId;
        ExpectedConfigVersion = expectedConfigVersion;
        ActualConfigVersion = actualConfigVersion;
    }

    public Guid ProjectId { get; }

    public int ExpectedConfigVersion { get; }

    public int ActualConfigVersion { get; }
}
