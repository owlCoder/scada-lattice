using ScadaLattice.Application.Exceptions;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// SC-01 input rules for caller-supplied idempotency keys.
/// </summary>
public static class IdempotencyKeyRules
{
    public const int MaxLength = 128;

    /// <summary>
    /// Requires 1 to 128 ASCII letters, digits, hyphens, underscores, dots, or colons.
    /// Returns the key unchanged: casing and whitespace are not normalized.
    /// </summary>
    public static string Require(string? key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > MaxLength)
        {
            throw new InvalidIdempotencyKeyException();
        }

        foreach (var character in key)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_' or '.' or ':'))
            {
                throw new InvalidIdempotencyKeyException();
            }
        }

        return key;
    }
}
