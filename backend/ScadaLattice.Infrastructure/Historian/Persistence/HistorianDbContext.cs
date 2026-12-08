using Microsoft.EntityFrameworkCore;

namespace ScadaLattice.Infrastructure.Historian.Persistence;

public sealed class HistorianDbContext(DbContextOptions<HistorianDbContext> options) : DbContext(options)
{
    public DbSet<TagReadingRecord> TagReadings => Set<TagReadingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new TagReadingRecordConfiguration());
    }
}