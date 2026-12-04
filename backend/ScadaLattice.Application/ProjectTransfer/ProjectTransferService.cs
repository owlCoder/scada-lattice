using System.Text.Json;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Moves project configuration through registered sections in two phases:
/// every section is described and checked first, and only a fully valid document is written.
/// Sections are exported and imported in registration order.
/// </summary>
public sealed class ProjectTransferService
{
    private readonly IReadOnlyList<IProjectConfigSection> _sections;
    private readonly TimeProvider _timeProvider;

    public ProjectTransferService(IEnumerable<IProjectConfigSection> sections, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(sections);
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _sections = sections.ToList().AsReadOnly();

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in _sections)
        {
            if (string.IsNullOrWhiteSpace(section.Name) || string.IsNullOrWhiteSpace(section.Version))
            {
                throw new InvalidOperationException("A configuration section needs a name and a version.");
            }

            if (!names.Add(section.Name))
            {
                throw new InvalidOperationException($"Configuration section '{section.Name}' is registered more than once.");
            }
        }
    }

    public async Task<ProjectExportDocument> CreateSnapshotAsync(
        ScadaProject project,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        var sections = new List<ProjectExportSection>(_sections.Count);
        foreach (var section in _sections)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var data = await section.ExportAsync(project.Id, cancellationToken).ConfigureAwait(false);
            sections.Add(new ProjectExportSection(section.Name, section.Version, data.Clone()));
        }

        return new ProjectExportDocument(
            ProjectExportFormat.Name,
            ProjectExportFormat.CurrentSchemaVersion,
            _timeProvider.GetUtcNow(),
            new ProjectExportSource(project.Id, project.Name, project.ConfigVersion),
            sections.AsReadOnly());
    }

    /// <summary>
    /// Checks the document without writing anything. Throws a <see cref="ProjectTransferException"/> on the first failing rule.
    /// </summary>
    public void Validate(ProjectExportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Plan(document);
    }

    /// <summary>
    /// Validates the document and writes its sections into an existing project, using fresh identifiers.
    /// Runs in the caller's transaction; a failure leaves rollback to the transaction owner.
    /// </summary>
    public async Task ImportAsync(
        ProjectExportDocument document,
        Guid destinationProjectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (destinationProjectId == Guid.Empty)
        {
            throw new ArgumentException("A destination project is required.", nameof(destinationProjectId));
        }

        var plan = Plan(document);
        var idMap = new IdMap();
        foreach (var (section, data) in plan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await section.ImportAsync(destinationProjectId, data, idMap, cancellationToken).ConfigureAwait(false);
        }
    }

    private IReadOnlyList<(IProjectConfigSection Section, JsonElement Data)> Plan(
        ProjectExportDocument document)
    {
        var supplied = new Dictionary<string, ProjectExportSection>(StringComparer.Ordinal);
        for (var index = 0; index < document.Sections.Count; index++)
        {
            var section = document.Sections[index];
            var registered = _sections.FirstOrDefault(item => string.Equals(item.Name, section.Name, StringComparison.Ordinal));
            if (registered is null
                || !string.Equals(registered.Version, section.Version, StringComparison.Ordinal)
                || !supplied.TryAdd(section.Name, section))
            {
                throw new UnknownSectionException($"$.sections[{index}]");
            }
        }

        var plan = _sections
            .Where(section => supplied.ContainsKey(section.Name))
            .Select(section => (Section: section, Data: supplied[section.Name].Data))
            .ToList();

        var manifests = plan
            .Select(item => (item.Section.Name, Manifest: item.Section.Describe(item.Data)))
            .ToList();

        var errors = new List<SectionValidationError>();
        var declared = new HashSet<ConfigReference>();
        foreach (var (name, manifest) in manifests)
        {
            errors.AddRange(manifest.Issues.Select(issue => new SectionValidationError(name, issue.Path, issue.Message)));
            foreach (var id in manifest.DeclaredIds)
            {
                if (!declared.Add(id))
                {
                    errors.Add(new SectionValidationError(name, "$", $"An element of kind '{id.Kind}' is declared more than once."));
                }
            }
        }

        if (errors.Count > 0)
        {
            throw new SectionInvalidException(errors.AsReadOnly());
        }

        foreach (var (name, manifest) in manifests)
        {
            if (manifest.ProjectReferences.Any(projectId => projectId != document.Source.ProjectId))
            {
                throw new ForeignProjectReferenceException(name);
            }
        }

        foreach (var (name, manifest) in manifests)
        {
            var missing = manifest.References.FirstOrDefault(reference => !declared.Contains(reference));
            if (missing is not null)
            {
                throw new DanglingReferenceException(name, missing.Kind);
            }
        }

        return plan;
    }
}
