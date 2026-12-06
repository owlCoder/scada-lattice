namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// A domain rule that forbids one command of one simulator instance in an unsuitable state (specification SC-06 and
/// glossary: Interlock). Rules are data: the core does not know which process a rule protects. Immutable; switching a
/// manual block returns a new rule through <see cref="WithManualBlock"/>.
/// </summary>
/// <remarks>
/// When <see cref="AppliesWhen"/> is set, the rule applies only to requests whose argument satisfies it.
/// When the rule applies and <see cref="BlockWhen"/> holds, or cannot be verified, the command is blocked.
/// </remarks>
public sealed class InterlockRule
{
    public const int MaxCommandIdLength = CommandExecution.MaxCommandIdLength;
    public const int MaxDescriptionLength = 256;

    private InterlockRule(
        Guid id,
        Guid projectId,
        Guid instanceId,
        string commandId,
        ArgumentCondition? appliesWhen,
        InterlockCondition blockWhen,
        string description)
    {
        Id = id;
        ProjectId = projectId;
        InstanceId = instanceId;
        CommandId = commandId;
        AppliesWhen = appliesWhen;
        BlockWhen = blockWhen;
        Description = description;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    /// <summary>The simulator instance whose command the rule guards. A rule never affects another instance.</summary>
    public Guid InstanceId { get; }

    /// <summary>The guarded command as the simulator manifest declares it, for example <c>set_pump</c>.</summary>
    public string CommandId { get; }

    /// <summary>Optional restriction to requests whose argument satisfies the condition; null means every request.</summary>
    public ArgumentCondition? AppliesWhen { get; }

    public InterlockCondition BlockWhen { get; }

    /// <summary>Readable explanation shown in the GUI and the audit log when the rule blocks a command.</summary>
    public string Description { get; }

    public static InterlockRule Create(
        Guid id,
        Guid projectId,
        Guid instanceId,
        string? commandId,
        ArgumentCondition? appliesWhen,
        InterlockCondition? blockWhen,
        string? description)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidInterlockRuleException("id", "Interlock rule id is required.");
        }

        if (projectId == Guid.Empty)
        {
            throw new InvalidInterlockRuleException("projectId", "Project id is required.");
        }

        if (instanceId == Guid.Empty)
        {
            throw new InvalidInterlockRuleException("instanceId", "Instance id is required.");
        }

        if (string.IsNullOrEmpty(commandId) || commandId.Length > MaxCommandIdLength || commandId.Any(char.IsControl))
        {
            throw new InvalidInterlockRuleException(
                "commandId",
                $"Command id is required and must have at most {MaxCommandIdLength} characters without control characters.");
        }

        if (blockWhen is null)
        {
            throw new InvalidInterlockRuleException("blockWhen", "A blocking condition is required.");
        }

        var text = description?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxDescriptionLength)
        {
            throw new InvalidInterlockRuleException(
                "description",
                $"Description is required and must have at most {MaxDescriptionLength} characters.");
        }

        return new InterlockRule(id, projectId, instanceId, commandId, appliesWhen, blockWhen, text);
    }

    /// <summary>Returns the rule with its manual block switched on or off. Fails for a tag comparison rule.</summary>
    public InterlockRule WithManualBlock(bool active) =>
        new(Id, ProjectId, InstanceId, CommandId, AppliesWhen, BlockWhen.WithActive(active), Description);
}
