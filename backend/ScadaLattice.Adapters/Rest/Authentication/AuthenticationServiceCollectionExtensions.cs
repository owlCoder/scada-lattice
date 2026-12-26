using Microsoft.AspNetCore.Authentication.JwtBearer;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Infrastructure.Authentication;

namespace ScadaLattice.Adapters.Rest.Authentication;

public static class AuthenticationServiceCollectionExtensions
{
    /// <summary>
    /// Registers login, password hashing, token issuing and JWT bearer authentication.
    /// The credential store is registered with the chosen storage (InMemory or Postgres).
    /// </summary>
    public static IServiceCollection AddScadaAuthentication(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var options = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        var settings = JwtSettings.Create(options, environment.IsDevelopment());

        services.AddSingleton(settings);
        services.AddSingleton<ITokenIssuer, JwtTokenIssuer>();
        services.AddSingleton<IPasswordHashing, IdentityPasswordHashing>();
        services.AddScoped<LoginHandler>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(bearer =>
            {
                // Default inbound mapping turns "sub" into ClaimTypes.NameIdentifier for HttpCurrentUser.
                bearer.MapInboundClaims = true;
                bearer.TokenValidationParameters = settings.CreateValidationParameters();
            });

        return services;
    }
}
