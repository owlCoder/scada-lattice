using Microsoft.EntityFrameworkCore;
using Npgsql;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Repository;

public sealed class HmiRepository : IHmiRepository
{
    private const string PublishedState = "PUBLISHED";
    private const string ScreenNameConstraint = "uq_hmi_screens_project_id_name";
    private static readonly HashSet<string> VersionConflictConstraints = new(StringComparer.Ordinal)
    {
        "uq_hmi_screen_versions_screen_id_version_number",
        "ux_one_draft_per_screen",
        "ux_one_published_per_screen"
    };

    private readonly HmiDbContext _context;
    private readonly IHmiUnitOfWork _unitOfWork;

    public HmiRepository(HmiDbContext context, IHmiUnitOfWork unitOfWork)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    public async Task<HmiScreen?> GetScreenAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default)
    {
        var entity = await _context.HmiScreens
            .AsNoTracking()
            .Include(screen => screen.Versions)
            .SingleOrDefaultAsync(
                screen => screen.Id == screenId && screen.ProjectId == projectId,
                cancellationToken);
        return entity is null ? null : HmiMapper.ToDomain(entity);
    }

    public async Task<HmiScreen?> GetByProjectAndNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default)
    {
        var entity = await _context.HmiScreens
            .AsNoTracking()
            .Include(screen => screen.Versions)
            .SingleOrDefaultAsync(
                screen => screen.ProjectId == projectId && screen.Name == name,
                cancellationToken);
        return entity is null ? null : HmiMapper.ToDomain(entity);
    }

    public async Task<IReadOnlyList<HmiScreen>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var entities = await _context.HmiScreens
            .AsNoTracking()
            .Include(screen => screen.Versions)
            .Where(screen => screen.ProjectId == projectId)
            .OrderBy(screen => screen.Name)
            .ToListAsync(cancellationToken);
        return entities.Select(HmiMapper.ToDomain).ToList();
    }

    public async Task<HmiScreenVersion?> GetPublishedVersionAsync(Guid projectId, Guid screenId, CancellationToken cancellationToken = default)
    {
        var entity = await _context.HmiScreenVersions
            .AsNoTracking()
            .Where(version => version.ScreenId == screenId
                              && version.State == PublishedState
                              && _context.HmiScreens.Any(
                                  screen => screen.Id == screenId && screen.ProjectId == projectId))
            .SingleOrDefaultAsync(cancellationToken);
        return entity is null ? null : HmiMapper.ToDomain(entity);
    }

    public async Task AddScreenAsync(HmiScreen screen, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(screen);

        await _context.HmiScreens.AddAsync(HmiMapper.ToEntity(screen), cancellationToken);
        await SaveAsync(screen, expectedEditVersion: 0, cancellationToken);
    }

    public async Task UpdateScreenAsync(HmiScreen screen, int expectedEditVersion, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(screen);

        await _unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var entity = await _context.HmiScreens
                .Include(row => row.Versions)
                .SingleOrDefaultAsync(row => row.Id == screen.Id, token)
                ?? throw new KeyNotFoundException($"HMI screen '{screen.Id}' was not found.");

            _context.Entry(entity).Property(row => row.EditVersion).OriginalValue = expectedEditVersion;
            HmiMapper.CopyTo(entity, screen);

            var domainById = screen.Versions.ToDictionary(version => version.Id);
            foreach (var row in entity.Versions.Where(r => r.State == PublishedState).ToList())
            {
                if (domainById.TryGetValue(row.Id, out var domainVersion)
                    && domainVersion.State != ScreenState.Published)
                {
                    HmiMapper.CopyTo(row, screen.Id, domainVersion);
                }
            }

            await SaveAsync(screen, expectedEditVersion, token);

            foreach (var version in screen.Versions)
            {
                var versionEntity = entity.Versions.SingleOrDefault(row => row.Id == version.Id);
                if (versionEntity is null)
                    entity.Versions.Add(HmiMapper.ToEntity(screen.Id, version));
                else
                    HmiMapper.CopyTo(versionEntity, screen.Id, version);
            }

            await SaveAsync(screen, expectedEditVersion, token);
        }, cancellationToken);
    }

    private async Task SaveAsync(HmiScreen screen, int expectedEditVersion, CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var current = await _context.HmiScreens
                .AsNoTracking()
                .Where(row => row.Id == screen.Id)
                .Select(row => (int?)row.EditVersion)
                .SingleOrDefaultAsync(cancellationToken);

            throw new HmiConcurrencyException(screen.Id, expectedEditVersion, current);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg)
        {
            if (string.Equals(pg.ConstraintName, ScreenNameConstraint, StringComparison.Ordinal))
            {
                throw new HmiDuplicateScreenNameException(screen.ProjectId, screen.Name);
            }

            if (pg.ConstraintName is not null && VersionConflictConstraints.Contains(pg.ConstraintName))
            {
                throw new HmiConcurrencyException(screen.Id, expectedEditVersion, currentEditVersion: null);
            }

            throw;
        }
    }
}
