using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres;

internal static class TagMapper
{
    public static TagRecord ToRecord(TagDefinition tag)
    {
        var record = new TagRecord
        {
            Id = tag.Id,
            ProjectId = tag.ProjectId,
            SourceKind = TagTokens.ToToken(tag.SourceKind),
            SourceId = tag.SourceId,
            Key = tag.Key,
            DataType = TagTokens.ToToken(tag.DataType),
            Access = TagTokens.ToToken(tag.Access),
            Unit = tag.Unit
        };

        if (tag.DataType == TagDataType.Integer)
        {
            record.MinInteger = tag.Range?.Min?.AsInteger();
            record.MaxInteger = tag.Range?.Max?.AsInteger();
        }
        else
        {
            record.MinFloat = tag.Range?.Min?.AsFloat();
            record.MaxFloat = tag.Range?.Max?.AsFloat();
        }

        return record;
    }

    /// <summary>Goes through <see cref="TagDefinition.Create"/>, so a stored row passes the same rules as a new tag.</summary>
    public static TagDefinition ToDomain(TagRecord record)
    {
        if (!TagTokens.TryParseDataType(record.DataType, out var dataType)
            || !TagTokens.TryParseAccess(record.Access, out var access))
        {
            throw new InvalidOperationException($"Stored tag {record.Id} has an unknown data type or access.");
        }

        var isInteger = dataType == TagDataType.Integer;
        return TagDefinition.Create(
            record.Id,
            record.ProjectId,
            ToSourceKind(record.SourceKind),
            record.SourceId,
            record.Key,
            dataType,
            access,
            record.Unit,
            isInteger ? ToBound(record.MinInteger) : ToBound(record.MinFloat),
            isInteger ? ToBound(record.MaxInteger) : ToBound(record.MaxFloat));
    }

    public static TagSourceKind ToSourceKind(string token) =>
        TagTokens.TryParseSourceKind(token, out var kind)
            ? kind
            : throw new InvalidOperationException("A stored tag has an unknown source kind.");

    private static TagValue? ToBound(long? bound) => bound is null ? null : TagValue.Integer(bound.Value);

    private static TagValue? ToBound(double? bound) => bound is null ? null : TagValue.Float(bound.Value);
}
