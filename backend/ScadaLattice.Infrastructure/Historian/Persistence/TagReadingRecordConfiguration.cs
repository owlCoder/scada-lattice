using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ScadaLattice.Infrastructure.Historian.Persistence;

public sealed class TagReadingRecordConfiguration : IEntityTypeConfiguration<TagReadingRecord>
{
    public void Configure(EntityTypeBuilder<TagReadingRecord> builder)
    {
        builder.ToTable("tag_readings");

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).UseIdentityByDefaultColumn();

        builder.Property(x => x.SourceKind).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.ValueType).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Quality).HasConversion<string>().HasMaxLength(16);

        builder.HasIndex(x => new { x.TagId, x.Sequence }).IsUnique();
        builder.HasIndex(x => new { x.ProjectId, x.TagId, x.SimulatedAtSeconds });
        builder.HasIndex(x => new { x.ProjectId, x.TagId, x.ReceivedAt });
    }
}