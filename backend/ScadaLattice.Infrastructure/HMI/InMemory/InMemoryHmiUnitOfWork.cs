using ScadaLattice.Application.HMI.Interfaces;

namespace ScadaLattice.Infrastructure.HMI.InMemory
{
    public sealed class InMemoryHmiUnitOfWork: IHmiUnitOfWork
    {
        private readonly InMemoryHmiRepository _repository;
        private readonly AsyncLocal<int> _transactionDepth = new();

        public InMemoryHmiUnitOfWork(InMemoryHmiRepository repository)
        {
            _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        }

        public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            if (_transactionDepth.Value > 0)
                return await work(cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();

            var snapshot = _repository.Capture();
            _transactionDepth.Value++;
            try
            {
                return await work(cancellationToken);
            }
            catch
            {
                _repository.Restore(snapshot);
                throw;
            }
            finally
            {
                _transactionDepth.Value--;
            }
        }

        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(work);

            await ExecuteInTransactionAsync<bool>(async token =>
            {
                await work(token);
                return true;
            }, cancellationToken);
        }
    }
}
