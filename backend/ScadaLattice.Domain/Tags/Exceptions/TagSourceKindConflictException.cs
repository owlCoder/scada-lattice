namespace ScadaLattice.Domain.Tags;

/// <summary>
/// A source id is already used with another kind in this project, for example a dataset id equal to an instance id.
/// Nothing was written.
/// </summary>
public sealed class TagSourceKindConflictException : TagException
{
    public const string ErrorCode = "TAG_SOURCE_KIND_CONFLICT";

    public TagSourceKindConflictException(Guid projectId, Guid sourceId, TagSourceKind existing, TagSourceKind requested)
        : base(ErrorCode, "The source is already registered with another kind.")
    {
        ProjectId = projectId;
        SourceId = sourceId;
        Existing = existing;
        Requested = requested;
    }

    public Guid ProjectId { get; }

    public Guid SourceId { get; }

    public TagSourceKind Existing { get; }

    public TagSourceKind Requested { get; }
}
