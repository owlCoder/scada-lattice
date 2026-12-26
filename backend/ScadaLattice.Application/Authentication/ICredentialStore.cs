namespace ScadaLattice.Application.Authentication;

/// <summary>
/// Stores password hashes next to, but separate from, the account identity.
/// The domain User stays an opaque identifier; credentials are an authentication concern.
/// </summary>
public interface ICredentialStore
{
    /// <summary>Returns the stored password hash, or null when the account has no credentials.</summary>
    Task<string?> GetPasswordHashAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts or replaces the password hash.
    /// Returns false when the target account does not exist.
    /// </summary>
    Task<bool> SetPasswordHashAsync(string userId, string passwordHash, CancellationToken cancellationToken = default);
}
