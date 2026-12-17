using ScadaLattice.Domain.Commands.Interlocks;

namespace ScadaLattice.Infrastructure.Commands;

/// <summary>
/// Process-local interlock rules for Development and tests. Rules are immutable, so stored objects are returned as
/// they are; switching a manual block replaces the stored rule. Every read and write runs under one lock.
/// </summary>
public sealed class InMemoryInterlockRuleRepository : IInterlockRuleRepository
{
    private readonly object _gate = new();

    // A list keeps the insertion order, which is the evaluation order.
    private readonly List<InterlockRule> _rules = new();

    public Task<IReadOnlyList<InterlockRule>> GetAsync(
        Guid projectId,
        Guid instanceId,
        string commandId,
        CancellationToken cancellationToken = default)
    {
        RequireId(projectId, "projectId");
        RequireId(instanceId, "instanceId");
        if (string.IsNullOrEmpty(commandId))
        {
            throw new InvalidInterlockRuleException("commandId", "Command id is required.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            IReadOnlyList<InterlockRule> rules = _rules
                .Where(rule => rule.ProjectId == projectId
                    && rule.InstanceId == instanceId
                    && string.Equals(rule.CommandId, commandId, StringComparison.Ordinal))
                .ToList()
                .AsReadOnly();
            return Task.FromResult(rules);
        }
    }

    public Task AddAsync(InterlockRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (IndexOf(rule.Id) >= 0)
            {
                throw new DuplicateInterlockRuleException(rule.Id);
            }

            _rules.Add(rule);
        }

        return Task.CompletedTask;
    }

    public Task<InterlockRule> SetManualBlockAsync(
        Guid projectId,
        Guid ruleId,
        bool active,
        CancellationToken cancellationToken = default)
    {
        RequireId(projectId, "projectId");
        RequireId(ruleId, "ruleId");
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var index = IndexOf(ruleId);
            if (index < 0 || _rules[index].ProjectId != projectId)
            {
                throw new InterlockRuleNotFoundException(projectId, ruleId);
            }

            var updated = _rules[index].WithManualBlock(active);
            _rules[index] = updated;
            return Task.FromResult(updated);
        }
    }

    private int IndexOf(Guid ruleId) => _rules.FindIndex(rule => rule.Id == ruleId);

    private static void RequireId(Guid id, string field)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidInterlockRuleException(field, "Identifier is required.");
        }
    }
}
