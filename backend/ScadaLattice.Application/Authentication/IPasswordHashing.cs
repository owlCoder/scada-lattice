namespace ScadaLattice.Application.Authentication;

/// <summary>
/// One-way password hashing. Passwords are never stored or logged in plain text.
/// </summary>
public interface IPasswordHashing
{
    /// <summary>Returns a salted hash. Hashing the same password twice gives different results.</summary>
    string Hash(string password);

    /// <summary>
    /// Checks a password against a stored hash. When <paramref name="passwordHash"/> is null the work
    /// of a real check is still done and false is returned, so response time does not reveal
    /// which accounts exist.
    /// </summary>
    bool Verify(string? passwordHash, string password);
}
