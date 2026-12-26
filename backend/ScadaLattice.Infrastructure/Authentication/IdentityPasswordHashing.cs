using Microsoft.AspNetCore.Identity;
using ScadaLattice.Application.Authentication;

namespace ScadaLattice.Infrastructure.Authentication;

/// <summary>
/// Password hashing from the maintained ASP.NET Core Identity library (PBKDF2 with a random salt).
/// Only the hasher is used; the Identity user store is not.
/// </summary>
public sealed class IdentityPasswordHashing : IPasswordHashing
{
    // The hasher does not use the user object; any reference type works.
    private const string Subject = "user";

    private static readonly PasswordHasher<string> Hasher = new();

    // Verified when the account is unknown, so that case costs the same as a wrong password.
    private static readonly string UnknownAccountHash =
        Hasher.HashPassword(Subject, Guid.NewGuid().ToString("N"));

    public string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        return Hasher.HashPassword(Subject, password);
    }

    public bool Verify(string? passwordHash, string password)
    {
        ArgumentNullException.ThrowIfNull(password);
        try
        {
            var result = Hasher.VerifyHashedPassword(Subject, passwordHash ?? UnknownAccountHash, password);
            return passwordHash is not null && result != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            // A corrupted stored hash is a failed login, not a server error.
            return false;
        }
    }
}
