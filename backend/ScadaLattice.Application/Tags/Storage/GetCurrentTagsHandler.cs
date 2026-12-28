using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Application.Tags.Storage;

/// <summary>One tag and its current value, or null when no reading of the tag was accepted yet.</summary>
public sealed record CurrentTag(TagDefinition Definition, CurrentTagValue? Value);

/// <summary>
/// The tags of a project with their current values, for the live view (SC-04). It does not check access: the endpoint
/// that calls it must require the <c>ProjectRead</c> permission (SC-12).
/// </summary>
public sealed class GetCurrentTagsHandler
{
    private readonly ITagLookup _tags;
    private readonly ICurrentTagValueStore _values;

    public GetCurrentTagsHandler(ITagLookup tags, ICurrentTagValueStore values)
    {
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
        _values = values ?? throw new ArgumentNullException(nameof(values));
    }

    /// <summary>Returns the tags ordered by source and key.</summary>
    /// <param name="projectId">The project whose tags are read.</param>
    /// <param name="sourceId">Only the tags of this simulator instance or CSV dataset, or null for all of them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<IReadOnlyList<CurrentTag>> HandleAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        var tags = await _tags.ListAsync(projectId, sourceId, cancellationToken).ConfigureAwait(false);
        // One read for all values, instead of one per tag.
        var values = (await _values.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(value => value.Reading.ProjectId == projectId)
            .ToDictionary(value => value.Reading.TagId);
        return tags.Select(tag => new CurrentTag(tag, values.GetValueOrDefault(tag.Id))).ToList();
    }
}
