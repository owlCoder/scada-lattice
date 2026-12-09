using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Datasets;

public sealed class DatasetTagRegistrar
{
    private readonly ITagRegistry _registry;

    public DatasetTagRegistrar(ITagRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public static IReadOnlyList<TagDefinition> ToDefinitions(Guid projectId, Guid datasetId, DatasetMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);

        return mapping.ValueColumns
            .Select(column => TagDefinition.Create(
                Guid.NewGuid(),
                projectId,
                TagSourceKind.Csv,
                datasetId,
                column.TagKey,
                column.DataType,
                TagAccess.Read,
                column.Unit,
                column.Range?.Min,
                column.Range?.Max))
            .ToList()
            .AsReadOnly();
    }

    // One call, so either all tags are stored or none.
    public Task RegisterAsync(
        Guid projectId,
        Guid datasetId,
        DatasetMapping mapping,
        CancellationToken cancellationToken = default) =>
        _registry.AddAsync(ToDefinitions(projectId, datasetId, mapping), cancellationToken);
}