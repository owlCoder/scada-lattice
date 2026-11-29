namespace ScadaLattice.Domain.Project;

/// <summary>
/// Runs project persistence work in one transaction. Used by the import flow to commit or roll back as a whole.
/// The delegate must not start its own competing transaction, and it must not be nested.
/// </summary>
public interface IUnitOfWork
{
    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default);
}
