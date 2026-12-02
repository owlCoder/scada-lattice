namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Typed signal of a project (specification 4.1, SC-04). Immutable.
/// <see cref="Id"/> is the stable identity used by HMI bindings, history and export/import.
/// (<see cref="ProjectId"/>, <see cref="SourceId"/>, <see cref="Key"/>) is the natural key used by telemetry;
/// the registry keeps it unique.
/// </summary>
public sealed class TagDefinition : IEquatable<TagDefinition>
{
    public const int MaxUnitLength = 16;

    private TagDefinition(
        Guid id,
        Guid projectId,
        TagSourceKind sourceKind,
        Guid sourceId,
        string key,
        TagDataType dataType,
        TagAccess access,
        string? unit,
        TagRange? range)
    {
        Id = id;
        ProjectId = projectId;
        SourceKind = sourceKind;
        SourceId = sourceId;
        Key = key;
        DataType = dataType;
        Access = access;
        Unit = unit;
        Range = range;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    public TagSourceKind SourceKind { get; }

    /// <summary>Simulator instance id for <see cref="TagSourceKind.Simulator"/>, dataset id for <see cref="TagSourceKind.Csv"/>.</summary>
    public Guid SourceId { get; }

    public string Key { get; }

    public TagDataType DataType { get; }

    public TagAccess Access { get; }

    /// <summary>Engineering unit such as <c>%</c>, or null. A boolean tag has no unit.</summary>
    public string? Unit { get; }

    /// <summary>Declared range, or null. A boolean tag has no range.</summary>
    public TagRange? Range { get; }

    /// <summary>
    /// Creates a definition. The caller assigns <paramref name="id"/>, for example a new id or one mapped through an import id map.
    /// Range bounds must have the type of the tag, for example <c>TagValue.Integer(0)</c> for an integer tag.
    /// </summary>
    public static TagDefinition Create(
        Guid id,
        Guid projectId,
        TagSourceKind sourceKind,
        Guid sourceId,
        string key,
        TagDataType dataType,
        TagAccess access,
        string? unit = null,
        TagValue? min = null,
        TagValue? max = null)
    {
        RequireId(id, "id");
        RequireId(projectId, "projectId");
        RequireId(sourceId, "sourceId");

        if (!Enum.IsDefined(sourceKind))
        {
            throw new InvalidTagDefinitionException("sourceKind", "Unknown tag source kind.");
        }

        var normalizedKey = TagKeyRules.Require(key);

        if (!Enum.IsDefined(dataType))
        {
            throw new InvalidTagDefinitionException("dataType", "Unknown tag data type.");
        }

        if (!Enum.IsDefined(access))
        {
            throw new InvalidTagDefinitionException("access", "Unknown tag access.");
        }

        var normalizedUnit = NormalizeUnit(dataType, unit);
        var range = TagRange.Create(dataType, min, max);

        return new TagDefinition(id, projectId, sourceKind, sourceId, normalizedKey, dataType, access, normalizedUnit, range);
    }

    public bool Equals(TagDefinition? other) =>
        other is not null
        && Id == other.Id
        && ProjectId == other.ProjectId
        && SourceKind == other.SourceKind
        && SourceId == other.SourceId
        && string.Equals(Key, other.Key, StringComparison.Ordinal)
        && DataType == other.DataType
        && Access == other.Access
        && string.Equals(Unit, other.Unit, StringComparison.Ordinal)
        && Equals(Range, other.Range);

    public override bool Equals(object? obj) => obj is TagDefinition other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Id, ProjectId, SourceId, Key);

    private static void RequireId(Guid value, string field)
    {
        if (value == Guid.Empty)
        {
            throw new InvalidTagDefinitionException(field, "Identifier is required.");
        }
    }

    private static string? NormalizeUnit(TagDataType dataType, string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit))
        {
            return null;
        }

        if (dataType == TagDataType.Boolean)
        {
            throw new InvalidTagDefinitionException("unit", "A boolean tag has no unit.");
        }

        var trimmed = unit.Trim();
        if (trimmed.Any(char.IsControl))
        {
            throw new InvalidTagDefinitionException("unit", "Tag unit cannot contain control characters.");
        }

        if (trimmed.EnumerateRunes().Count() > MaxUnitLength)
        {
            throw new InvalidTagDefinitionException("unit", $"Tag unit cannot exceed {MaxUnitLength} characters.");
        }

        return trimmed;
    }
}
