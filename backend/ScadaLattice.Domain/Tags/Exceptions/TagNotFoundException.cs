namespace ScadaLattice.Domain.Tags;

/// <summary>
/// The tag does not exist in the project. Also used when the tag belongs to another project, so that no foreign data is revealed.
/// The registry returns null instead of throwing; use cases and telemetry intake throw this.
/// </summary>
public sealed class TagNotFoundException : TagException
{
    public const string ErrorCode = "TAG_NOT_FOUND";

    public TagNotFoundException(Guid projectId, Guid tagId)
        : base(ErrorCode, "Tag was not found.")
    {
        ProjectId = projectId;
        TagId = tagId;
    }

    public TagNotFoundException(Guid projectId, Guid sourceId, string key)
        : base(ErrorCode, "Tag was not found.")
    {
        ProjectId = projectId;
        SourceId = sourceId;
        Key = key;
    }

    public Guid ProjectId { get; }

    public Guid? TagId { get; }

    public Guid? SourceId { get; }

    public string? Key { get; }
}
