using Microsoft.EntityFrameworkCore;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

public sealed class HmiDbContext : DbContext
{
    public HmiDbContext(DbContextOptions<HmiDbContext> options)
        : base(options)
    {
    }

    public DbSet<HmiScreenEntity> HmiScreens => Set<HmiScreenEntity>();

    public DbSet<HmiScreenVersionEntity> HmiScreenVersions => Set<HmiScreenVersionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(HmiDbContext).Assembly,
            type => type.Namespace == typeof(HmiDbContext).Namespace);
    }
}
