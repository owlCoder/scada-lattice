using System.Text.Json;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository;

/// <summary>Maps the outcome text sent by the team ports to the audit outcome.</summary>
internal static class AuditOutcomeText
{
    public static AuditOutcome Parse(string? outcome) => outcome switch
    {
        "SUCCEEDED" => AuditOutcome.Succeeded,
        "DENIED" => AuditOutcome.Denied,
        "FAILED" => AuditOutcome.Failed,
        _ => throw new InvalidAuditEventException("Outcome must be SUCCEEDED, DENIED or FAILED.")
    };
}

/// <summary>Builds the JSON text that AuditEvent expects for the previous and new state.</summary>
internal static class AuditStateJson
{
    public static string? Build(string? state, int? stateVersion)
    {
        if (state is null && stateVersion is null)
        {
            return null;
        }

        var parts = new Dictionary<string, object>();
        if (state is not null)
        {
            parts["state"] = state;
        }

        if (stateVersion is not null)
        {
            parts["stateVersion"] = stateVersion.Value;
        }

        return JsonSerializer.Serialize(parts);
    }
}