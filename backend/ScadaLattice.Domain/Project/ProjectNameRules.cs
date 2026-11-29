namespace ScadaLattice.Domain.Project;

public enum ProjectNameViolation
{
    Missing,
    TooShort,
    TooLong,
    ContainsControlCharacter
}

/// <summary>
/// Name rules for <see cref="ScadaProject"/>. Uniqueness per owner is enforced by the repository, not here.
/// </summary>
public static class ProjectNameRules
{
    public const int MinLength = 3;
    public const int MaxLength = 100;

    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidProjectNameException(ProjectNameViolation.Missing, length: null);
        }

        var trimmed = name.Trim();
        if (trimmed.Any(char.IsControl))
        {
            throw new InvalidProjectNameException(ProjectNameViolation.ContainsControlCharacter, CharacterCount(trimmed));
        }

        var length = CharacterCount(trimmed);
        if (length < MinLength)
        {
            throw new InvalidProjectNameException(ProjectNameViolation.TooShort, length);
        }

        if (length > MaxLength)
        {
            throw new InvalidProjectNameException(ProjectNameViolation.TooLong, length);
        }

        return trimmed;
    }

    public static int CharacterCount(string value) => value.EnumerateRunes().Count();
}
