using System.Text.Json;
using System.Text.RegularExpressions;

namespace ScadaLattice.Domain.Audit;

/// <summary>
/// One immutable audit record: who did what, to what, when, and how it ended (specification 9.4 and SC-09).
/// An event is never changed or deleted after it is stored. Every event is created through <see cref="Create"/>,
/// which is the one place where the model rules are enforced.
/// </summary>
public sealed class AuditEvent
{
    public const int MaxIdentifierLength = 128;
    public const int MaxActionLength = 64;
    public const int MaxReasonLength = 64;
    public const int MaxVersionLength = 64;

    // Lowercase "area.verb" with optional further parts, for example command.execute or user.role.assign.
    private static readonly Regex ActionFormat = new(
        @"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    // Stable reason code in the same style as the API error codes, for example FORBIDDEN.
    private static readonly Regex ReasonFormat = new(
        @"^[A-Z][A-Z0-9_]*\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private AuditEvent(
        Guid id,
        DateTimeOffset occurredAt,
        AuditCategory category,
        string action,
        AuditOutcome outcome,
        string correlationId,
        string? actorId,
        Guid? projectId,
        Guid? instanceId,
        string? resourceId,
        string? reason,
        string? previousState,
        string? newState,
        string? version)
    {
        Id = id;
        OccurredAt = occurredAt;
        Category = category;
        Action = action;
        Outcome = outcome;
        CorrelationId = correlationId;
        ActorId = actorId;
        ProjectId = projectId;
        InstanceId = instanceId;
        ResourceId = resourceId;
        Reason = reason;
        PreviousState = previousState;
        NewState = newState;
        Version = version;
    }

    /// <summary>Unique identifier of this event.</summary>
    public Guid Id { get; }

    /// <summary>Real time of the event in UTC (offset +00:00). Not the simulation time.</summary>
    public DateTimeOffset OccurredAt { get; }

    public AuditCategory Category { get; }

    /// <summary>What was done, as <c>area.verb</c>, for example <c>alarm.ack</c>.</summary>
    public string Action { get; }

    public AuditOutcome Outcome { get; }

    /// <summary>Links every event of one request, and the response the caller received.</summary>
    public string CorrelationId { get; }

    /// <summary>Who did it. Null when the system acted or nobody was signed in. Opaque text, not necessarily a UUID.</summary>
    public string? ActorId { get; }

    /// <summary>Project the event belongs to. Null for events outside any project.</summary>
    public Guid? ProjectId { get; }

    /// <summary>Simulator instance the event concerns. Null when none.</summary>
    public Guid? InstanceId { get; }

    /// <summary>What the action was done to, as text: a screen, alarm, command or tag id. Null when there is none.</summary>
    public string? ResourceId { get; }

    /// <summary>Stable reason code such as FORBIDDEN. Null exactly when the outcome is <see cref="AuditOutcome.Succeeded"/>.</summary>
    public string? Reason { get; }

    /// <summary>JSON text of the state before the change. Null when nothing changed or there was no earlier state.</summary>
    public string? PreviousState { get; }

    /// <summary>JSON text of the state after the change, in the same shape as <see cref="PreviousState"/>.</summary>
    public string? NewState { get; }

    /// <summary>Configuration version after the change, as text. Null when the event is not a versioned change.</summary>
    public string? Version { get; }

    /// <summary>
    /// Creates an event or throws <see cref="InvalidAuditEventException"/>.
    /// <paramref name="previousState"/> and <paramref name="newState"/> must be JSON text. A plain value is a JSON string
    /// with quotes, for example <c>"\"RUNNING\""</c>, which <c>JsonSerializer.Serialize("RUNNING")</c> produces.
    /// Callers must never put passwords or tokens in them. As a safeguard, values under keys such as
    /// <c>password</c> or <c>token</c>, and bearer or JWT values, are stored as <c>"***"</c>.
    /// </summary>
    public static AuditEvent Create(
        Guid id,
        DateTimeOffset occurredAt,
        AuditCategory category,
        string action,
        AuditOutcome outcome,
        string correlationId,
        string? actorId = null,
        Guid? projectId = null,
        Guid? instanceId = null,
        string? resourceId = null,
        string? reason = null,
        string? previousState = null,
        string? newState = null,
        string? version = null)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidAuditEventException("Event id is required.");
        }

        if (occurredAt.Offset != TimeSpan.Zero)
        {
            throw new InvalidAuditEventException("OccurredAt must be a UTC timestamp (offset +00:00).");
        }

        if (!Enum.IsDefined(category))
        {
            throw new InvalidAuditEventException($"Unknown audit category '{category}'.");
        }

        if (!Enum.IsDefined(outcome))
        {
            throw new InvalidAuditEventException($"Unknown audit outcome '{outcome}'.");
        }

        if (projectId == Guid.Empty)
        {
            throw new InvalidAuditEventException("Project id cannot be an empty id. Use null for no project.");
        }

        if (instanceId == Guid.Empty)
        {
            throw new InvalidAuditEventException("Instance id cannot be an empty id. Use null for no instance.");
        }

        return new AuditEvent(
            id,
            occurredAt,
            category,
            RequireAction(action),
            outcome,
            RequireText(correlationId, "Correlation id", MaxIdentifierLength),
            OptionalText(actorId, "Actor id", MaxIdentifierLength),
            projectId,
            instanceId,
            OptionalText(resourceId, "Resource id", MaxIdentifierLength),
            RequireReasonFor(outcome, reason),
            OptionalJson(previousState, "Previous state"),
            OptionalJson(newState, "New state"),
            OptionalText(version, "Version", MaxVersionLength));
    }

    private static string RequireAction(string? action)
    {
        var text = RequireText(action, "Action", MaxActionLength);
        if (!ActionFormat.IsMatch(text))
        {
            throw new InvalidAuditEventException(
                $"Action '{text}' must be lowercase area.verb, for example command.execute.");
        }

        return text;
    }

    private static string? RequireReasonFor(AuditOutcome outcome, string? reason)
    {
        if (outcome == AuditOutcome.Succeeded)
        {
            if (reason is not null)
            {
                throw new InvalidAuditEventException("A succeeded event cannot have a reason.");
            }

            return null;
        }

        var text = RequireText(reason, "Reason", MaxReasonLength);
        if (!ReasonFormat.IsMatch(text))
        {
            throw new InvalidAuditEventException(
                $"Reason '{text}' must be an uppercase code such as FORBIDDEN, not free text.");
        }

        return text;
    }

    private static string RequireText(string? value, string name, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidAuditEventException($"{name} is required.");
        }

        var trimmed = value.Trim();
        if (trimmed.Any(char.IsControl))
        {
            throw new InvalidAuditEventException($"{name} cannot contain control characters.");
        }

        if (trimmed.Length > maxLength)
        {
            throw new InvalidAuditEventException($"{name} cannot exceed {maxLength} characters.");
        }

        return trimmed;
    }

    private static string? OptionalText(string? value, string name, int maxLength) =>
        value is null ? null : RequireText(value, name, maxLength);

    private static string? OptionalJson(string? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidAuditEventException($"{name} cannot be blank. Use null for no state.");
        }

        try
        {
            return AuditStateRedactor.Redact(value);
        }
        catch (JsonException)
        {
            throw new InvalidAuditEventException($"{name} must be valid JSON text.");
        }
        catch (ArgumentException)
        {
            throw new InvalidAuditEventException($"{name} cannot contain duplicate keys.");
        }
    }
}
