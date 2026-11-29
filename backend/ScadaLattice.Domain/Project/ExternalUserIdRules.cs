namespace ScadaLattice.Domain.Project;

/// <summary>
/// Opaque user identifier from SC-12. This module stores it and does not interpret accounts, roles, or sessions.
/// </summary>
public static class ExternalUserIdRules
{
    public const int MaxLength = 128;

    public static string Normalize(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new InvalidExternalUserIdException("User id is required.");
        }

        var trimmed = userId.Trim();
        if (trimmed.Any(char.IsControl))
        {
            throw new InvalidExternalUserIdException("User id cannot contain control characters.");
        }

        if (ProjectNameRules.CharacterCount(trimmed) > MaxLength)
        {
            throw new InvalidExternalUserIdException($"User id cannot exceed {MaxLength} characters.");
        }

        return trimmed;
    }
}
