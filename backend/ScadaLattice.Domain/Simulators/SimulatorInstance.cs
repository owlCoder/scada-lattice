using System.Collections.ObjectModel;

namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// One registered simulator instance in a project (specification 4.1).
/// Lifecycle operations return new immutable snapshots of the instance.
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
        IReadOnlyDictionary<string, double> parameters,
        InstanceState state,
        int stateVersion,
        TimeSpan simulatedAt)
    {
        Id = id;
        ProjectId = projectId;
        DefinitionId = definitionId;
        Name = name;
        Parameters = parameters;
        State = state;
        StateVersion = stateVersion;
        SimulatedAt = simulatedAt;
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
            new ReadOnlyDictionary<string, double>(
                new Dictionary<string, double>(parameters, StringComparer.Ordinal)),
            InstanceState.Ready,
            InitialStateVersion,
            TimeSpan.Zero);
    }

    public SimulatorInstance Start(int expectedStateVersion) =>
        Transition(LifecycleOperation.Start, expectedStateVersion);

    public SimulatorInstance Pause(int expectedStateVersion) =>
        Transition(LifecycleOperation.Pause, expectedStateVersion);

    public SimulatorInstance Resume(int expectedStateVersion) =>
        Transition(LifecycleOperation.Resume, expectedStateVersion);

    public SimulatorInstance Stop(int expectedStateVersion) =>
        Transition(LifecycleOperation.Stop, expectedStateVersion);

    public SimulatorInstance Reset(int expectedStateVersion) =>
        Transition(LifecycleOperation.Reset, expectedStateVersion);

    public static InstanceState GetNextState(
        InstanceState state,
        LifecycleOperation operation) =>
        (state, operation) switch
        {
            (InstanceState.Ready, LifecycleOperation.Start) =>
                InstanceState.Running,

            (InstanceState.Running, LifecycleOperation.Pause) =>
                InstanceState.Paused,

            (InstanceState.Paused, LifecycleOperation.Resume) =>
                InstanceState.Running,

            (InstanceState.Running or InstanceState.Paused, LifecycleOperation.Stop) =>
                InstanceState.Stopped,

            (InstanceState.Paused or InstanceState.Stopped or InstanceState.Error,
                LifecycleOperation.Reset) =>
                InstanceState.Ready,

            _ => throw new InvalidStateTransitionException(state, operation.ToString())
        };

    /// <summary>Advances simulation time after a successful model step without changing the state version.</summary>
    public SimulatorInstance AdvanceTime(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(elapsed), "The simulation step must be positive.");
        }

        if (State != InstanceState.Running)
        {
            throw new InvalidStateTransitionException(State, nameof(AdvanceTime));
        }

        return WithState(State, StateVersion, SimulatedAt + elapsed);
    }

    /// <summary>Records an applied simulator command without changing the lifecycle state.</summary>
    public SimulatorInstance RecordCommandApplied(int expectedStateVersion)
    {
        EnsureExpectedStateVersion(expectedStateVersion);

        if (State != InstanceState.Running)
        {
            throw new InvalidStateTransitionException(State, nameof(RecordCommandApplied));
        }

        return WithState(State, checked(StateVersion + 1), SimulatedAt);
    }

    public SimulatorInstance MarkError(int expectedStateVersion)
    {
        EnsureExpectedStateVersion(expectedStateVersion);

        if (State != InstanceState.Running)
        {
            throw new InvalidStateTransitionException(State, nameof(MarkError));
        }

        return WithState(
            InstanceState.Error,
            checked(StateVersion + 1),
            SimulatedAt);
    }

    private SimulatorInstance Transition(
        LifecycleOperation operation,
        int expectedStateVersion)
    {
        EnsureExpectedStateVersion(expectedStateVersion);

        var nextState = GetNextState(State, operation);

        var simulatedAt = operation == LifecycleOperation.Reset
            ? TimeSpan.Zero
            : SimulatedAt;

        return WithState(
            nextState,
            checked(StateVersion + 1),
            simulatedAt);
    }

    private void EnsureExpectedStateVersion(int expectedStateVersion)
    {
        if (expectedStateVersion < InitialStateVersion)
        {
            throw new InvalidInstanceException(
                "expectedStateVersion",
                "Expected state version must be positive.");
        }

        if (expectedStateVersion != StateVersion)
        {
            throw new StateVersionConflictException(
                expectedStateVersion, StateVersion);
        }
    }

    private SimulatorInstance WithState(
        InstanceState state,
        int stateVersion,
        TimeSpan simulatedAt) =>
        new(
            Id,
            ProjectId,
            DefinitionId,
            Name,
            Parameters,
            state,
            stateVersion,
            simulatedAt);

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
