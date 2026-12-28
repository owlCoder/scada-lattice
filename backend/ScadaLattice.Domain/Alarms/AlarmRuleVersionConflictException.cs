namespace ScadaLattice.Domain.Alarms;

public sealed class AlarmRuleVersionConflictException(Guid ruleId, int expectedVersion, int actualVersion)
    : Exception($"Alarm rule {ruleId} is at version {actualVersion}; expected version {expectedVersion}.")
{
    public Guid RuleId { get; } = ruleId;

    public int ExpectedVersion { get; } = expectedVersion;

    public int ActualVersion { get; } = actualVersion;
}
