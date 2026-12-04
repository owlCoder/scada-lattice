namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// One registered simulator instance in a project (specification 4.1). It is immutable: registration creates it
/// in <see cref="InstanceState.Ready"/> with simulation time zero, and SC-03 owns every later state change.
/// </summary>
public sealed class SimulatorInstance
{
    public const int MaxNameLength = 64;
    public const int InitialStateVersion = 1;

    private SimulatorInstance(
        Guid id,
        Guid projectId,
        string definitionId,
        string name,
        IReadOnlyDictionary<string, double> parameters)
    {
        Id = id;
        ProjectId = projectId;
        DefinitionId = definitionId;
        Name = name;
        Parameters = parameters;
        State = InstanceState.Ready;
        StateVersion = InitialStateVersion;
        SimulatedAt = TimeSpan.Zero;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    public string DefinitionId { get; }

    /// <summary>Readable name, unique in the project, for example <c>tank-01</c>.</summary>
    public string Name { get; }

    /// <summary>The parameters the instance was registered with. A reset returns the model to these values.</summary>
    public IReadOnlyDictionary<string, double> Parameters { get; }

    public InstanceState State { get; }

    public int StateVersion { get; }

    public TimeSpan SimulatedAt { get; }

    public static SimulatorInstance CreateReady(
        Guid id,
        Guid projectId,
        string definitionId,
        string? name,
        IReadOnlyDictionary<string, double> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        if (id == Guid.Empty)
        {
            throw new InvalidInstanceException("instanceId", "Instance id is required.");
        }

        if (projectId == Guid.Empty)
        {
            throw new InvalidInstanceException("projectId", "Project id is required.");
        }

        if (string.IsNullOrEmpty(definitionId))
        {
            throw new InvalidInstanceException("definitionId", "Definition id is required.");
        }

        return new SimulatorInstance(
            id,
            projectId,
            definitionId,
            NormalizeName(name),
            new Dictionary<string, double>(parameters, StringComparer.Ordinal));
    }

    /// <summary>Trims the name and requires 1 to 64 characters without control characters.</summary>
    public static string NormalizeName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new InvalidInstanceException("name", "Instance name is required.");
        }

        if (trimmed.Length > MaxNameLength)
        {
            throw new InvalidInstanceException("name", $"Instance name cannot exceed {MaxNameLength} characters.");
        }

        if (trimmed.Any(char.IsControl))
        {
            throw new InvalidInstanceException("name", "Instance name cannot contain control characters.");
        }

        return trimmed;
    }
}
