using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ScadaLattice.Infrastructure.CurrentTagValues.Postgres;

internal sealed class TagCurrentValueConfiguration : IEntityTypeConfiguration<TagCurrentValueRecord>
{
    public void Configure(EntityTypeBuilder<TagCurrentValueRecord> value)
    {
        value.ToTable("tag_current_values", table =>
        {
            table.HasCheckConstraint(
                "ck_tag_current_values_value",
                "num_nonnulls(value_float, value_integer, value_boolean) = 1"
                + " OR (num_nonnulls(value_float, value_integer, value_boolean) = 0 AND reading_quality = 'BAD')");
            table.HasCheckConstraint(
                "ck_tag_current_values_reading_quality", "reading_quality IN ('GOOD', 'UNCERTAIN', 'BAD', 'STALE')");
            table.HasCheckConstraint(
                "ck_tag_current_values_quality", "quality = reading_quality OR quality = 'STALE'");
            table.HasCheckConstraint(
                "ck_tag_current_values_reliable_value",
                "num_nonnulls(reliable_value_float, reliable_value_integer, reliable_value_boolean)"
                + " = num_nonnulls(reliable_measured_at)");
            table.HasCheckConstraint("ck_tag_current_values_sequence", "sequence >= 0");
            table.HasCheckConstraint("ck_tag_current_values_simulated_at", "simulated_at_ticks >= 0");
        });

        value.HasKey(row => row.TagId).HasName("pk_tag_current_values");
        value.Property(row => row.TagId).HasColumnName("tag_id").ValueGeneratedNever();
        value.Property(row => row.ValueFloat).HasColumnName("value_float");
        value.Property(row => row.ValueInteger).HasColumnName("value_integer");
        value.Property(row => row.ValueBoolean).HasColumnName("value_boolean");
        value.Property(row => row.ReadingQuality).HasColumnName("reading_quality").HasMaxLength(16).IsRequired();
        value.Property(row => row.Quality).HasColumnName("quality").HasMaxLength(16).IsRequired();
        value.Property(row => row.Sequence).HasColumnName("sequence");
        value.Property(row => row.SimulatedAtTicks).HasColumnName("simulated_at_ticks");
        value.Property(row => row.ReceivedAt).HasColumnName("received_at");
        value.Property(row => row.MeasuredAt).HasColumnName("measured_at");
        value.Property(row => row.ReliableValueFloat).HasColumnName("reliable_value_float");
        value.Property(row => row.ReliableValueInteger).HasColumnName("reliable_value_integer");
        value.Property(row => row.ReliableValueBoolean).HasColumnName("reliable_value_boolean");
        value.Property(row => row.ReliableMeasuredAt).HasColumnName("reliable_measured_at");

        // Removing a tag removes its current value.
        value.HasOne(row => row.Tag)
            .WithOne()
            .HasForeignKey<TagCurrentValueRecord>(row => row.TagId)
            .HasConstraintName("fk_tag_current_values_tags")
            .OnDelete(DeleteBehavior.Cascade);
    }
}
