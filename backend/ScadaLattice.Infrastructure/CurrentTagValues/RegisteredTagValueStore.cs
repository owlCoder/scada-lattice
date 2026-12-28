using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

/// <summary>
/// Keeps in-memory current values only while their tags exist, as the foreign key does in PostgreSQL. Without it the
/// values of a removed simulator would stay, become STALE and be recorded in the audit for tags that no longer exist.
/// </summary>
public sealed class RegisteredTagValueStore : ICurrentTagValueStore
{
    private readonly InMemoryCurrentTagValueStore _values;
    private readonly ITagLookup _tags;

    public RegisteredTagValueStore(InMemoryCurrentTagValueStore values, ITagLookup tags)
    {
        _values = values ?? throw new ArgumentNullException(nameof(values));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
    }

    public async Task<CurrentTagValue?> GetAsync(
        Guid projectId,
        Guid tagId,
        CancellationToken cancellationToken = default)
    {
        var value = await _values.GetAsync(projectId, tagId, cancellationToken).ConfigureAwait(false);
        return value is not null && await ExistsAsync(value.Reading, cancellationToken).ConfigureAwait(false) ? value : null;
    }

    /// <summary>The background check reads this list regularly, so values of removed tags are also forgotten here.</summary>
    public async Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default)
    {
        var existing = new List<CurrentTagValue>();
        foreach (var value in await _values.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (await ExistsAsync(value.Reading, cancellationToken).ConfigureAwait(false))
            {
                existing.Add(value);
            }
            else
            {
                _values.Remove(value.Reading.TagId);
            }
        }

        return existing;
    }

    /// <exception cref="TagNotFoundException">The tag was removed after its reading was accepted.</exception>
    public async Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (!await ExistsAsync(reading, cancellationToken).ConfigureAwait(false))
        {
            throw new TagNotFoundException(reading.ProjectId, reading.TagId);
        }

        return await _values.ApplyAsync(reading, cancellationToken).ConfigureAwait(false);
    }

    public Task MarkStaleAsync(
        Guid projectId,
        Guid tagId,
        DateTimeOffset expectedMeasuredAt,
        CancellationToken cancellationToken = default) =>
        _values.MarkStaleAsync(projectId, tagId, expectedMeasuredAt, cancellationToken);

    private async Task<bool> ExistsAsync(TagReading reading, CancellationToken cancellationToken) =>
        await _tags.GetAsync(reading.ProjectId, reading.TagId, cancellationToken).ConfigureAwait(false) is not null;
}
