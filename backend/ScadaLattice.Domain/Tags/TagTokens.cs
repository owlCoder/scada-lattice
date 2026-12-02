namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Text tokens of the tag enums, as used by manifests, telemetry, export files and storage. Tokens are case-sensitive.
/// Parsing returns false for an unknown token so the caller decides how to report it.
/// </summary>
public static class TagTokens
{
    private static readonly TokenMap<TagDataType> DataTypes = new(
        (TagDataType.Float, "float"),
        (TagDataType.Integer, "integer"),
        (TagDataType.Boolean, "boolean"));

    private static readonly TokenMap<TagAccess> Accesses = new(
        (TagAccess.Read, "read"),
        (TagAccess.ReadWrite, "readwrite"));

    private static readonly TokenMap<TagQuality> Qualities = new(
        (TagQuality.Good, "GOOD"),
        (TagQuality.Uncertain, "UNCERTAIN"),
        (TagQuality.Bad, "BAD"),
        (TagQuality.Stale, "STALE"));

    private static readonly TokenMap<TagSourceKind> SourceKinds = new(
        (TagSourceKind.Simulator, "simulator"),
        (TagSourceKind.Csv, "csv"));

    public static string ToToken(TagDataType value) => DataTypes.ToToken(value);

    public static string ToToken(TagAccess value) => Accesses.ToToken(value);

    public static string ToToken(TagQuality value) => Qualities.ToToken(value);

    public static string ToToken(TagSourceKind value) => SourceKinds.ToToken(value);

    public static bool TryParseDataType(string? token, out TagDataType value) => DataTypes.TryParse(token, out value);

    public static bool TryParseAccess(string? token, out TagAccess value) => Accesses.TryParse(token, out value);

    public static bool TryParseQuality(string? token, out TagQuality value) => Qualities.TryParse(token, out value);

    public static bool TryParseSourceKind(string? token, out TagSourceKind value) => SourceKinds.TryParse(token, out value);

    private sealed class TokenMap<TEnum>
        where TEnum : struct, Enum
    {
        private readonly Dictionary<TEnum, string> _tokens = new();
        private readonly Dictionary<string, TEnum> _values = new(StringComparer.Ordinal);

        public TokenMap(params (TEnum Value, string Token)[] pairs)
        {
            foreach (var (value, token) in pairs)
            {
                _tokens.Add(value, token);
                _values.Add(token, value);
            }
        }

        public string ToToken(TEnum value) =>
            _tokens.TryGetValue(value, out var token)
                ? token
                : throw new ArgumentOutOfRangeException(nameof(value), value, "Unknown value.");

        public bool TryParse(string? token, out TEnum value)
        {
            if (token is not null && _values.TryGetValue(token, out value))
            {
                return true;
            }

            value = default;
            return false;
        }
    }
}
