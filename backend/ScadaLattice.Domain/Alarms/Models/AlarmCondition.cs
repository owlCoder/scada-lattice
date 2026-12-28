using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms;

namespace ScadaLattice.Domain.Alarms.Models;

/// <summary>
/// Version 1 alarm condition tree. Concrete condition kinds are serialized by an Infrastructure adapter,
/// never by the domain itself.
/// </summary>
public abstract record AlarmCondition
{
    public const int CurrentSchemaVersion = 1;

    public abstract IReadOnlySet<Guid> ReferencedTagIds { get; }
}

/// <summary>A numeric threshold with a hysteresis band and optional activation delay.</summary>
public sealed record ThresholdAlarmCondition : AlarmCondition
{
    private ThresholdAlarmCondition(
        Guid tagId,
        AlarmThresholdDirection direction,
        double activationThreshold,
        double hysteresis,
        TimeSpan delay)
    {
        TagId = tagId;
        Direction = direction;
        ActivationThreshold = activationThreshold;
        Hysteresis = hysteresis;
        Delay = delay;
    }

    public Guid TagId { get; }

    public AlarmThresholdDirection Direction { get; }

    public double ActivationThreshold { get; }

    public double Hysteresis { get; }

    public double ClearThreshold => Direction == AlarmThresholdDirection.High
        ? ActivationThreshold - Hysteresis
        : ActivationThreshold + Hysteresis;

    public TimeSpan Delay { get; }

    public override IReadOnlySet<Guid> ReferencedTagIds => new HashSet<Guid> { TagId };

    public static ThresholdAlarmCondition Create(
        Guid tagId,
        AlarmThresholdDirection direction,
        double activationThreshold,
        double hysteresis,
        TimeSpan delay)
    {
        if (tagId == Guid.Empty)
        {
            throw new InvalidAlarmConditionException("tagId", "Tag id is required.");
        }

        if (!Enum.IsDefined(direction))
        {
            throw new InvalidAlarmConditionException("direction", "Unknown threshold direction.");
        }

        if (!double.IsFinite(activationThreshold))
        {
            throw new InvalidAlarmConditionException("activationThreshold", "Threshold must be finite.");
        }

        if (!double.IsFinite(hysteresis) || hysteresis < 0)
        {
            throw new InvalidAlarmConditionException("hysteresis", "Hysteresis must be finite and non-negative.");
        }

        if (delay < TimeSpan.Zero)
        {
            throw new InvalidAlarmConditionException("delay", "Delay must be non-negative.");
        }

        if (!double.IsFinite(direction == AlarmThresholdDirection.High
            ? activationThreshold - hysteresis
            : activationThreshold + hysteresis))
        {
            throw new InvalidAlarmConditionException("hysteresis", "The calculated clear threshold must be finite.");
        }

        return new ThresholdAlarmCondition(tagId, direction, activationThreshold, hysteresis, delay);
    }
}

/// <summary>Condition that activates when a tag reports one of the specified non-normal qualities. Scenario 6.3</summary>
public sealed record QualityAlarmCondition : AlarmCondition
{
    private QualityAlarmCondition(Guid tagId, IReadOnlySet<TagQuality> qualities)
    {
        TagId = tagId;
        Qualities = qualities;
    }

    public Guid TagId { get; }

    public IReadOnlySet<TagQuality> Qualities { get; }

    public override IReadOnlySet<Guid> ReferencedTagIds => new HashSet<Guid> { TagId };

    public static QualityAlarmCondition Create(Guid tagId, IEnumerable<TagQuality> qualities)
    {
        if (tagId == Guid.Empty)
        {
            throw new InvalidAlarmConditionException("tagId", "Tag id is required.");
        }

        ArgumentNullException.ThrowIfNull(qualities);
        var set = new HashSet<TagQuality>(qualities);
        if (set.Count == 0 || set.Any(quality => !Enum.IsDefined(quality) || quality == TagQuality.Good))
        {
            throw new InvalidAlarmConditionException("qualities", "At least one non-GOOD quality is required.");
        }

        return new QualityAlarmCondition(tagId, set);
    }
}

/// <summary>A logical group for combining conditions from different tags.</summary>
public sealed record CompositeAlarmCondition : AlarmCondition
{
    private CompositeAlarmCondition(AlarmConditionGroupOperator @operator, IReadOnlyList<AlarmCondition> children)
    {
        Operator = @operator;
        Children = children;
        ReferencedTagIds = new HashSet<Guid>(children.SelectMany(child => child.ReferencedTagIds));
    }

    public AlarmConditionGroupOperator Operator { get; }

    public IReadOnlyList<AlarmCondition> Children { get; }

    public override IReadOnlySet<Guid> ReferencedTagIds { get; }

    public static CompositeAlarmCondition Create(
        AlarmConditionGroupOperator @operator,
        IEnumerable<AlarmCondition> children)
    {
        ArgumentNullException.ThrowIfNull(children);
        var items = children.ToList();
        if (!Enum.IsDefined(@operator) || items.Count < 2 || items.Any(child => child is null))
        {
            throw new InvalidAlarmConditionException("children", "A condition group needs a known operator and at least two conditions.");
        }

        return new CompositeAlarmCondition(@operator, items.AsReadOnly());
    }
}
