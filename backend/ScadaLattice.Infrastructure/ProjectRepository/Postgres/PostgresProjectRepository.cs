using Microsoft.EntityFrameworkCore;
using Npgsql;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

public sealed class PostgresProjectRepository : IProjectRepository
{
    private readonly ProjectDbContext _context;

    public PostgresProjectRepository(ProjectDbContext context)
    {
        _context = context;
    }

    public async Task<ScadaProject?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        ProjectIds.Require(id);
        var record = await Query().SingleOrDefaultAsync(row => row.Id == id, cancellationToken).ConfigureAwait(false);
        return record is null ? null : ProjectMapper.ToDomain(record);
    }

    public async Task SaveAsync(
        ScadaProject project,
        int expectedConfigVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ProjectIds.Require(project.Id);

        var ownsTransaction = _context.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false)
            : null;

        try
        {
            await SaveCoreAsync(project, expectedConfigVersion, cancellationToken).ConfigureAwait(false);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch (DbUpdateException exception) when (TryTranslateWriteConflict(exception, project, expectedConfigVersion, out var translated))
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }

            throw translated;
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }

            throw;
        }
        finally
        {
            if (ownsTransaction)
            {
                _context.ChangeTracker.Clear();
            }
        }
    }

    public async Task<IReadOnlyList<ScadaProject>> ListAsync(CancellationToken cancellationToken = default)
    {
        var records = await Query()
            .OrderBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.Select(ProjectMapper.ToDomain).ToList();
    }

    public Task<bool> ExistsByNameAsync(string ownerId, string name, CancellationToken cancellationToken = default)
    {
        var normalizedOwner = ExternalUserIdRules.Normalize(ownerId);
        var normalizedName = ProjectNameRules.Normalize(name);
        return _context.Projects.AsNoTracking()
            .AnyAsync(row => row.OwnerId == normalizedOwner && row.Name == normalizedName, cancellationToken);
    }

    private IQueryable<ProjectRecord> Query() =>
        _context.Projects.AsNoTracking().Include(row => row.Versions);

    private async Task SaveCoreAsync(ScadaProject project, int expectedConfigVersion, CancellationToken cancellationToken)
    {
        var existing = await Query().SingleOrDefaultAsync(row => row.Id == project.Id, cancellationToken)
            .ConfigureAwait(false);

        if (existing is null)
        {
            if (expectedConfigVersion != ProjectConfigVersions.NotStored)
            {
                throw new ProjectNotFoundException(project.Id);
            }

            ProjectSaveRules.EnsureInsert(project, expectedConfigVersion);
            var nameTaken = await _context.Projects.AsNoTracking().AnyAsync(
                row => row.OwnerId == project.Ownership.UserId && row.Name == project.Name,
                cancellationToken).ConfigureAwait(false);
            if (nameTaken)
            {
                throw new DuplicateProjectNameException(project.Ownership.UserId, project.Name);
            }

            _context.Projects.Add(ProjectMapper.ToNewRecord(project));
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        var current = ProjectMapper.ToDomain(existing);
        ProjectSaveRules.EnsureUpdate(current, project, expectedConfigVersion);

        // The version predicate is the optimistic lock: exactly one of two concurrent updates matches.
        var affected = await _context.Projects
            .Where(row => row.Id == project.Id && row.ConfigVersion == expectedConfigVersion)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.ConfigVersion, project.ConfigVersion)
                    .SetProperty(row => row.UpdatedAt, project.UpdatedAt)
                    .SetProperty(row => row.Name, project.Name)
                    .SetProperty(row => row.Status, ProjectMapper.ToStatusToken(project.Status))
                    .SetProperty(row => row.OwnerId, project.Ownership.UserId),
                cancellationToken)
            .ConfigureAwait(false);

        if (affected == 0)
        {
            var actual = await _context.Projects.AsNoTracking()
                .Where(row => row.Id == project.Id)
                .Select(row => (int?)row.ConfigVersion)
                .SingleOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (actual is null)
            {
                throw new ProjectNotFoundException(project.Id);
            }

            throw new ProjectVersionConflictException(project.Id, expectedConfigVersion, actual.Value);
        }

        _context.ProjectConfigVersions.Add(ProjectMapper.ToRecord(project.Id, project.Versions[^1]));
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool TryTranslateWriteConflict(
        DbUpdateException exception,
        ScadaProject project,
        int expectedConfigVersion,
        out ProjectException translated)
    {
        var postgres = FindPostgresException(exception);
        if (postgres is null || postgres.SqlState != PostgresErrorCodes.UniqueViolation)
        {
            translated = null!;
            return false;
        }

        if (postgres.ConstraintName == "uq_projects_owner_id_name")
        {
            translated = new DuplicateProjectNameException(project.Ownership.UserId, project.Name);
            return true;
        }

        translated = new ProjectVersionConflictException(
            project.Id,
            expectedConfigVersion,
            actualConfigVersion: expectedConfigVersion == ProjectConfigVersions.NotStored
                ? ProjectConfigVersions.Initial
                : expectedConfigVersion + 1);
        return true;
    }

    private static PostgresException? FindPostgresException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }
}
