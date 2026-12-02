namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Rules for the text key of a tag as written in manifests and telemetry, for example <c>level</c> or <c>pump.enabled</c>.
/// The key is unique per project and source. It is compared ordinally (case-sensitive) and is never trimmed.
/// </summary>
public static class TagKeyRules
{
    public const int MaxLength = 64;

    /// <summary>
    /// Requires 1 to 64 characters: an ASCII letter first, then ASCII letters, digits, dots, underscores or hyphens.
    /// Returns the key unchanged.
    /// </summary>
    public static string Require(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            throw new InvalidTagKeyException("Tag key is required.");
        }

        if (key.Length > MaxLength)
        {
            throw new InvalidTagKeyException($"Tag key cannot exceed {MaxLength} characters.");
        }

        if (!char.IsAsciiLetter(key[0]))
        {
            throw new InvalidTagKeyException("Tag key must start with an ASCII letter.");
        }

        foreach (var character in key)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-'))
            {
                throw new InvalidTagKeyException(
                    "Tag key may contain only ASCII letters, digits, dots, underscores and hyphens.");
            }
        }

        return key;
    }
}
