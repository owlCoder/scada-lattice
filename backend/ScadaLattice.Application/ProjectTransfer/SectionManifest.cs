namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Identifier of a configuration element as written in section data, for example a tag or a screen.
/// </summary>
public sealed record ConfigReference(string Kind, string Id);

/// <summary>
/// Content problem found by a section. Path points into the section data; message must not contain submitted values.
/// </summary>
public sealed record SectionIssue(string Path, string Message);

/// <summary>
/// What a section defines and references, collected before anything is written.
/// </summary>
/// <param name="DeclaredIds">Elements the section defines.</param>
/// <param name="References">Elements the section points to, in this or another section.</param>
/// <param name="ProjectReferences">Project identifiers the section data contains.</param>
/// <param name="Issues">Content problems; any issue rejects the whole transfer.</param>
public sealed record SectionManifest(
    IReadOnlyList<ConfigReference> DeclaredIds,
    IReadOnlyList<ConfigReference> References,
    IReadOnlyList<Guid> ProjectReferences,
    IReadOnlyList<SectionIssue> Issues);
