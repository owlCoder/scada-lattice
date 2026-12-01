namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Identity and supported schema versions of the project export file.
/// </summary>
public static class ProjectExportFormat
{
    public const string Name = "scadalattice-project";

    public const string CurrentSchemaVersion = "1.0";

    public static IReadOnlyList<string> SupportedSchemaVersions { get; } = Array.AsReadOnly(new[] { CurrentSchemaVersion });
}
