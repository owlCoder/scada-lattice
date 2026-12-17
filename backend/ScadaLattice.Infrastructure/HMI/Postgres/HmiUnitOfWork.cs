using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.HMI.Postgres.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ScadaLattice.Infrastructure.HMI.Postgres
{
    public sealed class HmiUnitOfWork : IHmiUnitOfWork
    {
        private readonly HmiDbContext _context;

        public HmiUnitOfWork(HmiDbContext context)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            if (_context.Database.CurrentTransaction is not null)
                return await work(cancellationToken);

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var result = await work(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }

        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            await ExecuteInTransactionAsync<bool>(async ct =>
            {
                await work(ct);
                return true;
            }, cancellationToken);
        }
    }
}
