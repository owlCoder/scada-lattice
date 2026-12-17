namespace ScadaLattice.Application.HMI.Interfaces
{
    public interface IHmiUnitOfWork
    {
        Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken = default);

        Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
    }
}
