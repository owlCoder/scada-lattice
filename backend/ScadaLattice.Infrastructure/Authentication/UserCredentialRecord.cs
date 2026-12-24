namespace ScadaLattice.Infrastructure.Authentication;

/// <summary>Row of user_credentials: the password hash of one account.</summary>
public sealed class UserCredentialRecord
{
    public string UserId { get; set; } = string.Empty;

    public string PasswordHash { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }
}
