using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.HmiTests.Support;

public sealed class FakeProjectAccessReader : IProjectAccessReader
{
    private readonly Dictionary<(Guid ProjectId, string ActorId), ProjectRole> _roles = new();

    public void SetRole(Guid projectId, string actorId, ProjectRole role) =>
        _roles[(projectId, actorId)] = role;

    public Task<ProjectRole?> GetRoleAsync(
        Guid projectId,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_roles.TryGetValue((projectId, actorId), out var role)
            ? (ProjectRole?)role
            : null);
    }
}

public sealed class FakeHmiAuditPort : IHmiAuditPort
{
    public List<HmiAuditEvent> Events { get; } = new();
    public Exception? Failure { get; set; }

    public Task WriteAsync(HmiAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is not null)
        {
            return Task.FromException(Failure);
        }

        Events.Add(auditEvent);
        return Task.CompletedTask;
    }
}

public sealed class FixedTimeProvider : TimeProvider
{
    private readonly DateTimeOffset _now;

    public FixedTimeProvider(DateTimeOffset now) => _now = now;

    public override DateTimeOffset GetUtcNow() => _now;
}

public sealed class EmptyTagLookup : ITagLookup
{
    public Task<TagDefinition?> GetAsync(
        Guid projectId,
        Guid tagId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<TagDefinition?>(null);

    public Task<TagDefinition?> FindAsync(
        Guid projectId,
        Guid sourceId,
        string key,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<TagDefinition?>(null);

    public Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TagDefinition>>(Array.Empty<TagDefinition>());
}
