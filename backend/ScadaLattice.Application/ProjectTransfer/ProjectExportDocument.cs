using System.Text.Json;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Project export file (format version 1.0). Section data is defined by the module that owns the section.
/// </summary>
public sealed record ProjectExportDocument(
    string Format,
    string SchemaVersion,
    DateTimeOffset ExportedAt,
    ProjectExportSource Source,
    IReadOnlyList<ProjectExportSection> Sections);

/// <summary>
/// Project the file was exported from. It never determines the owner of an imported project.
/// </summary>
public sealed record ProjectExportSource(Guid ProjectId, string Name, int ConfigVersion);

public sealed record ProjectExportSection(string Name, string Version, JsonElement Data);
