using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Commands;

/// <summary>
/// Stable fingerprint of a validated command request for <see cref="ICommandIdempotencyPort"/>: the command id, the
/// typed arguments in ordinal name order and the expected state version, hashed with SHA-256. The same request always
/// gives the same fingerprint; any change of command, argument value, argument type or version gives another one.
/// </summary>
public static class CommandFingerprint
{
    public static string Compute(string commandId, IReadOnlyDictionary<string, TagValue> args, int expectedStateVersion)
    {
        ArgumentNullException.ThrowIfNull(commandId);
        ArgumentNullException.ThrowIfNull(args);

        var text = new StringBuilder();
        Append(text, commandId);
        Append(text, expectedStateVersion.ToString(CultureInfo.InvariantCulture));
        foreach (var name in args.Keys.OrderBy(name => name, StringComparer.Ordinal))
        {
            var value = args[name];
            Append(text, name);
            Append(text, TagTokens.ToToken(value.DataType));
            Append(text, Format(value));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static string Format(TagValue value) => value.DataType switch
    {
        TagDataType.Float => value.AsFloat().ToString("R", CultureInfo.InvariantCulture),
        TagDataType.Integer => value.AsInteger().ToString(CultureInfo.InvariantCulture),
        _ => value.AsBoolean() ? "true" : "false"
    };

    // Each part is prefixed with its length, so no two different requests produce the same text.
    private static void Append(StringBuilder text, string part) =>
        text.Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part).Append(';');
}
