using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Loads the interlock rules of one command and exactly the tag values they need, then lets the pure
/// <see cref="InterlockEvaluator"/> decide. Keeps the command handler free of interlock details.
/// </summary>
public sealed class CommandInterlockGuard
{
    private readonly IInterlockRuleRepository _rules;
    private readonly ICurrentTagValues _tags;

    public CommandInterlockGuard(IInterlockRuleRepository rules, ICurrentTagValues tags)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _tags = tags ?? throw new ArgumentNullException(nameof(tags));
    }

    public async Task<InterlockDecision> CheckAsync(
        Guid projectId,
        Guid instanceId,
        string commandId,
        IReadOnlyDictionary<string, TagValue> args,
        CancellationToken cancellationToken = default)
    {
        var rules = await _rules.GetAsync(projectId, instanceId, commandId, cancellationToken).ConfigureAwait(false);
        if (rules.Count == 0)
        {
            return InterlockDecision.Allowed;
        }

        var keys = InterlockEvaluator.RequiredTagKeys(rules);
        var tags = keys.Count == 0
            ? new Dictionary<string, CurrentTagValue>(StringComparer.Ordinal)
            : await _tags.GetAsync(projectId, instanceId, keys, cancellationToken).ConfigureAwait(false);

        return InterlockEvaluator.Evaluate(rules, projectId, instanceId, commandId, args, tags);
    }
}
