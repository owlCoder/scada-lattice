namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Port for storing interlock rules. The command handler reads the rules of one command of one instance;
/// configuration adds rules and switches manual blocks.
/// </summary>
public interface IInterlockRuleRepository
{
    /// <summary>
    /// The rules of one command of one instance of a project, in the order they were added (the evaluation order).
    /// Returns an empty list when there are none. An empty identifier fails with <see cref="InvalidInterlockRuleException"/>.
    /// </summary>
    Task<IReadOnlyList<InterlockRule>> GetAsync(
        Guid projectId,
        Guid instanceId,
        string commandId,
        CancellationToken cancellationToken = default);

    /// <summary>Adds a rule. A repeated id fails with <see cref="DuplicateInterlockRuleException"/> and writes nothing.</summary>
    Task AddAsync(InterlockRule rule, CancellationToken cancellationToken = default);

    /// <summary>
    /// Switches the manual block of a rule on or off and returns the stored rule. A rule that does not exist in the
    /// project fails with <see cref="InterlockRuleNotFoundException"/>; a tag comparison rule fails with
    /// <see cref="InvalidInterlockRuleException"/>. Switching to the current state changes nothing.
    /// </summary>
    Task<InterlockRule> SetManualBlockAsync(
        Guid projectId,
        Guid ruleId,
        bool active,
        CancellationToken cancellationToken = default);
}
