using System.Text.Json;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// One section of a project's configuration in export, import and copy. Implemented by the module that owns the data.
/// </summary>
/// <remarks>
/// <see cref="ImportAsync"/> runs inside the caller's transaction and must not start its own.
/// Credentials and runtime data are never part of section data.
/// </remarks>
public interface IProjectConfigSection
{
    string Name { get; }

    string Version { get; }

    Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default);

    SectionManifest Describe(JsonElement data);

    Task ImportAsync(
        Guid destinationProjectId,
        JsonElement data,
        IIdMap idMap,
        CancellationToken cancellationToken = default);
}
