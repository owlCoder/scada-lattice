using ScadaLattice.Domain.Alarms;
using ScadaLattice.Domain.Alarms.Models;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Alarms;

/// <summary>
/// Validates alarm tag references through the tag port before a rule is stored. A tag from another project is
/// reported as missing, preserving the project boundary.
/// </summary>
public sealed class AlarmRuleTagValidator(ITagLookup tags)
{
    public async Task ValidateAsync(
        Guid projectId,
        Guid? instanceId,
        AlarmCondition condition,
        CancellationToken cancellationToken = default)
    {
        if (projectId == Guid.Empty)
        {
            throw new InvalidAlarmConditionException("projectId", "Project id is required.");
        }

        ArgumentNullException.ThrowIfNull(condition);
        var thresholdTagIds = GetThresholdTagIds(condition);
        foreach (var tagId in condition.ReferencedTagIds)
        {
            var tag = await tags.GetAsync(projectId, tagId, cancellationToken).ConfigureAwait(false);
            if (tag is null)
            {
                throw new TagNotFoundException(projectId, tagId);
            }

            if (instanceId is not null
                && (tag.SourceKind != TagSourceKind.Simulator || tag.SourceId != instanceId.Value))
            {
                throw new InvalidAlarmConditionException(
                    "tagId",
                    "An instance-scoped rule may only reference tags from that simulator instance.");
            }

            if (thresholdTagIds.Contains(tagId) && tag.DataType is not (TagDataType.Float or TagDataType.Integer))
            {
                throw new InvalidAlarmConditionException("tagId", "Threshold conditions require a numeric tag.");
            }
        }
    }

    private static HashSet<Guid> GetThresholdTagIds(AlarmCondition condition) => condition switch
    {
        ThresholdAlarmCondition threshold => [threshold.TagId],
        CompositeAlarmCondition composite => composite.Children
            .SelectMany(GetThresholdTagIds)
            .ToHashSet(),
        _ => []
    };
}
