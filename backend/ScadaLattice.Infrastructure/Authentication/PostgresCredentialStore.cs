using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.Authentication;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.Authentication;

public sealed class PostgresCredentialStore(ProjectDbContext context, TimeProvider timeProvider) : ICredentialStore
{
    public Task<string?> GetPasswordHashAsync(string userId, CancellationToken cancellationToken = default) =>
        context.UserCredentials.AsNoTracking()
            .Where(row => row.UserId == userId)
            .Select(row => row.PasswordHash)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<bool> SetPasswordHashAsync(
        string userId, string passwordHash, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();

        // The insert selects from users, so an account that does not exist changes nothing.
        var affected = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO user_credentials (user_id, password_hash, updated_at)
            SELECT id, {passwordHash}, {now} FROM users WHERE id = {userId}
            ON CONFLICT (user_id) DO UPDATE
                SET password_hash = EXCLUDED.password_hash, updated_at = EXCLUDED.updated_at
            """, cancellationToken);
        return affected == 1;
    }
}
