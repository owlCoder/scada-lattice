namespace ScadaLattice.Domain.Tags;

/// <summary>
/// A tag with the same id, or with the same key in the same project and source, already exists. Nothing was written.
/// </summary>
public sealed class DuplicateTagException : TagException
{
    public const string ErrorCode = "DUPLICATE_TAG";

    public DuplicateTagException(Guid projectId, Guid sourceId, string key)
        : base(ErrorCode, "The source already has a tag with this key.")
    {
        ProjectId = projectId;
        SourceId = sourceId;
        Key = key;
    }

    public DuplicateTagException(Guid tagId)
        : base(ErrorCode, "A tag with this id already exists.")
    {
        TagId = tagId;
    }

    public Guid? TagId { get; }

    public Guid? ProjectId { get; }

    public Guid? SourceId { get; }

    public string? Key { get; }
}
