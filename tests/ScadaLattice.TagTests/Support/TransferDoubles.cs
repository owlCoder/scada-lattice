using System.Text.Json;
using System.Text.Json.Nodes;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.TagTests.Support;

/// <summary>
/// A registry that fails on every call. Proves that a code path does not touch storage.
/// </summary>
internal sealed class ThrowingTagRegistry : ITagRegistry
{
    public Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
        throw Used();

    public Task<TagDefinition?> FindAsync(Guid projectId, Guid sourceId, string key, CancellationToken cancellationToken = default) =>
        throw Used();

    public Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default) =>
        throw Used();

    public Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default) =>
        throw Used();

    public Task<int> RemoveSourceAsync(Guid projectId, Guid sourceId, CancellationToken cancellationToken = default) =>
        throw Used();

    private static InvalidOperationException Used() => new("The tag registry must not be used here.");
}

/// <summary>
/// Passes every call to the real registry and remembers which projects received tags, so a test can find the
/// destination of a failed import or copy and check that it was rolled back.
/// </summary>
internal sealed class RecordingTagRegistry : ITagRegistry
{
    private readonly ITagRegistry _inner;
    private readonly List<Guid> _addedTo = new();

    public RecordingTagRegistry(ITagRegistry inner)
    {
        _inner = inner;
    }

    public IReadOnlyList<Guid> AddedTo
    {
        get
        {
            lock (_addedTo)
            {
                return _addedTo.Distinct().ToList();
            }
        }
    }

    /// <summary>How many times <see cref="AddAsync"/> was called.</summary>
    public int AddCalls { get; private set; }

    public Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default) =>
        _inner.GetAsync(projectId, tagId, cancellationToken);

    public Task<TagDefinition?> FindAsync(Guid projectId, Guid sourceId, string key, CancellationToken cancellationToken = default) =>
        _inner.FindAsync(projectId, sourceId, key, cancellationToken);

    public Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default) =>
        _inner.ListAsync(projectId, sourceId, cancellationToken);

    public Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default)
    {
        lock (_addedTo)
        {
            AddCalls++;
            _addedTo.AddRange(tags.Select(tag => tag.ProjectId));
        }

        return _inner.AddAsync(tags, cancellationToken);
    }

    public Task<int> RemoveSourceAsync(Guid projectId, Guid sourceId, CancellationToken cancellationToken = default) =>
        _inner.RemoveSourceAsync(projectId, sourceId, cancellationToken);
}

/// <summary>
/// A section registered after "tags" that fails on import, so the tags are already written when the transfer fails.
/// </summary>
internal sealed class FailingSection : IProjectConfigSection
{
    public string Name => "failing";

    public string Version => "1.0";

    public Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(JsonSerializer.SerializeToElement(new JsonObject()));

    public SectionManifest Describe(JsonElement data) => new(
        Array.Empty<ConfigReference>(), Array.Empty<ConfigReference>(), Array.Empty<Guid>(), Array.Empty<SectionIssue>());

    public Task ImportAsync(Guid destinationProjectId, JsonElement data, IIdMap idMap, CancellationToken cancellationToken = default) =>
        Task.FromException(new InvalidOperationException("The section after tags failed."));
}

internal sealed record UserStub(string? UserId) : ICurrentUser;

internal sealed class CorrelationStub : ICorrelationContext
{
    public string CorrelationId => "tags-transfer-1";
}
