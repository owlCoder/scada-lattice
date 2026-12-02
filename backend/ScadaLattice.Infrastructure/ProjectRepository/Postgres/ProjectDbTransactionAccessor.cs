using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

/// <summary>
/// Connection and current transaction of the scoped <see cref="ProjectDbContext"/>. A module with its own DbContext
/// joins the same unit of work by opening that context on <see cref="Connection"/> and calling
/// <c>Database.UseTransaction(CurrentTransaction)</c>. Only <see cref="PostgresUnitOfWork"/> commits or rolls back.
/// </summary>
public sealed class ProjectDbTransactionAccessor
{
    private readonly ProjectDbContext _context;

    public ProjectDbTransactionAccessor(ProjectDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public DbConnection Connection => _context.Database.GetDbConnection();

    public DbTransaction? CurrentTransaction => _context.Database.CurrentTransaction?.GetDbTransaction();
}
