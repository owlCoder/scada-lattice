using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ScadaLattice.Adapters.Rest.Authentication;

/// <summary>Validated JWT settings shared by the token issuer and the bearer handler.</summary>
public sealed class JwtSettings
{
    public const int MinimumKeyBytes = 32;
    public const int MaximumLifetimeMinutes = 24 * 60;

    private JwtSettings(string issuer, string audience, SymmetricSecurityKey signingKey, TimeSpan lifetime)
    {
        Issuer = issuer;
        Audience = audience;
        SigningKey = signingKey;
        Lifetime = lifetime;
    }

    public string Issuer { get; }

    public string Audience { get; }

    public SymmetricSecurityKey SigningKey { get; }

    public TimeSpan Lifetime { get; }

    /// <summary>
    /// Without a configured key, Development gets a random key for this process only:
    /// tokens stop working after a restart, but no secret is ever needed in the repository.
    /// Every other environment must configure Jwt:Key.
    /// </summary>
    public static JwtSettings Create(JwtOptions options, bool isDevelopment)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Issuer) || string.IsNullOrWhiteSpace(options.Audience))
        {
            throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");
        }

        if (options.ExpiresMinutes is < 1 or > MaximumLifetimeMinutes)
        {
            throw new InvalidOperationException(
                $"Jwt:ExpiresMinutes must be between 1 and {MaximumLifetimeMinutes}.");
        }

        byte[] keyBytes;
        if (string.IsNullOrWhiteSpace(options.Key))
        {
            if (!isDevelopment)
            {
                throw new InvalidOperationException(
                    "Jwt:Key is required outside Development. Set the Jwt__Key environment variable.");
            }

            keyBytes = RandomNumberGenerator.GetBytes(MinimumKeyBytes);
        }
        else
        {
            keyBytes = Encoding.UTF8.GetBytes(options.Key);
            if (keyBytes.Length < MinimumKeyBytes)
            {
                // The message names the rule only, never the configured value.
                throw new InvalidOperationException(
                    $"Jwt:Key must be at least {MinimumKeyBytes} bytes long.");
            }
        }

        return new JwtSettings(options.Issuer, options.Audience, new SymmetricSecurityKey(keyBytes),
            TimeSpan.FromMinutes(options.ExpiresMinutes));
    }

    public TokenValidationParameters CreateValidationParameters() => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = SigningKey,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        RequireSignedTokens = true,
        ValidateLifetime = true,
        RequireExpirationTime = true,
        ClockSkew = TimeSpan.FromSeconds(30)
    };
}
