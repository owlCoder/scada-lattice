using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags;

/// <summary>
/// The "tags" section of project export, import and copy (SC-04). Carries tag definitions only: telemetry and readings
/// are never part of it. On import every tag and every source gets a new id through the shared <see cref="IIdMap"/>,
/// while keys stay the same, so telemetry of the new sources resolves to the new tags.
/// </summary>
/// <remarks>
/// Sources are mapped with the kinds <see cref="InstanceKind"/> and <see cref="DatasetKind"/>, so the imported tags get
/// the same new source id as the section that owns the source. Simulator sources are also declared as references, so a
/// file with tags whose instance is missing is rejected. CSV sources are not declared yet, because no section declares
/// datasets. Register this section after the instance section and before screens.
/// </remarks>
public sealed class TagsConfigSection : IProjectConfigSection
{
    public const string SectionName = "tags";
    public const string SectionVersion = "1.0";

    /// <summary>Id map and <see cref="ConfigReference"/> kind of a tag.</summary>
    public const string TagKind = "tag";

    /// <summary>Id map kind of a simulator instance (SC-02).</summary>
    public const string InstanceKind = "instance";

    /// <summary>Id map kind of a CSV dataset (SC-11).</summary>
    public const string DatasetKind = "dataset";

    private readonly ITagRegistry _registry;

    public TagsConfigSection(ITagRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public string Name => SectionName;

    public string Version => SectionVersion;

    public async Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var tags = await _registry.ListAsync(projectId, null, cancellationToken).ConfigureAwait(false);
        return TagSectionFormat.Write(tags);
    }

    /// <summary>Checks the data without reading or writing storage.</summary>
    public SectionManifest Describe(JsonElement data)
    {
        var (tags, issues) = TagSectionFormat.Read(data);
        return new SectionManifest(
            tags.Select(tag => new ConfigReference(TagKind, tag.Id.ToString("D"))).ToList().AsReadOnly(),
            tags.Where(tag => tag.SourceKind == TagSourceKind.Simulator)
                .Select(tag => new ConfigReference(InstanceKind, tag.SourceId.ToString("D")))
                .Distinct()
                .ToList()
                .AsReadOnly(),
            Array.Empty<Guid>(),
            issues);
    }

    /// <summary>
    /// Adds all tags to the destination project in one registry call. Runs in the caller's transaction and does not
    /// start its own; it does not change the project's configuration version.
    /// </summary>
    public async Task ImportAsync(
        Guid destinationProjectId,
        JsonElement data,
        IIdMap idMap,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idMap);

        var (tags, issues) = TagSectionFormat.Read(data);
        if (issues.Count > 0)
        {
            throw new InvalidOperationException("The tags section must be described without issues before it is imported.");
        }

        var imported = tags
            .Select(tag => TagDefinition.Create(
                idMap.Map(TagKind, tag.Id),
                destinationProjectId,
                tag.SourceKind,
                idMap.Map(IdMapKindOf(tag.SourceKind), tag.SourceId),
                tag.Key,
                tag.DataType,
                tag.Access,
                tag.Unit,
                tag.Range?.Min,
                tag.Range?.Max))
            .ToList();

        await _registry.AddAsync(imported, cancellationToken).ConfigureAwait(false);
    }

    private static string IdMapKindOf(TagSourceKind sourceKind) => sourceKind switch
    {
        TagSourceKind.Simulator => InstanceKind,
        TagSourceKind.Csv => DatasetKind,
        _ => throw new ArgumentOutOfRangeException(nameof(sourceKind), sourceKind, "Unknown tag source kind.")
    };
}
