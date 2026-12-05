using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ScadaLattice.Domain.Audit;

/// <summary>
/// Replaces passwords, tokens and other secrets in audit state JSON with <see cref="Mask"/> (SC-09).
/// Masking rather than rejecting keeps the event, so a careless caller cannot prevent an action from being audited.
/// </summary>
internal static class AuditStateRedactor
{
    public const string Mask = "***";

    private static readonly string[] SensitiveKeyParts =
    {
        "password", "passwd", "passphrase", "secret", "token", "apikey",
        "authorization", "credential", "privatekey", "connectionstring", "cookie",
    };

    private static readonly Regex BearerValue = new(
        @"^\s*bearer\s+\S+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex JwtValue = new(
        @"^eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Returns <paramref name="json"/> unchanged when it holds no secrets, otherwise a masked copy.
    /// Throws <see cref="JsonException"/> for invalid JSON and <see cref="ArgumentException"/> for duplicate keys,
    /// which could otherwise hide a second secret behind the one that is masked.
    /// </summary>
    public static string Redact(string json)
    {
        var root = JsonNode.Parse(json);
        if (IsSensitiveValue(root))
        {
            return JsonSerializer.Serialize(Mask);
        }

        return RedactChildren(root) ? root!.ToJsonString() : json;
    }

    private static bool RedactChildren(JsonNode? node)
    {
        var changed = false;
        switch (node)
        {
            case JsonObject jsonObject:
                foreach (var (key, value) in jsonObject.ToList())
                {
                    if (value is not null && (IsSensitiveKey(key) || IsSensitiveValue(value)))
                    {
                        jsonObject[key] = Mask;
                        changed = true;
                    }
                    else
                    {
                        changed |= RedactChildren(value);
                    }
                }

                break;

            case JsonArray jsonArray:
                for (var index = 0; index < jsonArray.Count; index++)
                {
                    if (IsSensitiveValue(jsonArray[index]))
                    {
                        jsonArray[index] = Mask;
                        changed = true;
                    }
                    else
                    {
                        changed |= RedactChildren(jsonArray[index]);
                    }
                }

                break;
        }

        return changed;
    }

    private static bool IsSensitiveKey(string key)
    {
        var normalized = new string(key.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return normalized == "pwd" || SensitiveKeyParts.Any(normalized.Contains);
    }

    private static bool IsSensitiveValue(JsonNode? node) =>
        node is JsonValue value
        && value.TryGetValue<string>(out var text)
        && (BearerValue.IsMatch(text) || JwtValue.IsMatch(text));
}
