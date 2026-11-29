using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

public sealed class PostgresUnitOfWork : IUnitOfWork
{
    private readonly ProjectDbContext _context;

    public PostgresUnitOfWork(ProjectDbContext context)
    {
        _context = context;
    }

    public async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (_context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("Unit of work cannot be nested.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);
        try
        {
            await work(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
        finally
        {
            _context.ChangeTracker.Clear();
        }
    }
}
