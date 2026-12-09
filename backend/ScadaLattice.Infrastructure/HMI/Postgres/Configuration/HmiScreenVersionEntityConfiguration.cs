using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

public sealed class HmiScreenVersionEntityConfiguration : IEntityTypeConfiguration<HmiScreenVersionEntity>
{
    public void Configure(EntityTypeBuilder<HmiScreenVersionEntity> version)
    {
        version.ToTable("hmi_screen_versions", table =>
        {
            table.HasCheckConstraint(
                "ck_hmi_screen_versions_state",
                "state IN ('DRAFT','PUBLISHED','ARCHIVED')");
            table.HasCheckConstraint(
                "ck_hmi_screen_versions_published_pair",
                "((state IN ('PUBLISHED','ARCHIVED') AND published_by IS NOT NULL AND published_at IS NOT NULL) OR (state = 'DRAFT' AND published_by IS NULL AND published_at IS NULL))");
        });

        version.HasKey(row => row.Id).HasName("pk_hmi_screen_versions");
        version.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        version.Property(row => row.ScreenId).HasColumnName("screen_id").IsRequired();
        version.Property(row => row.VersionNumber).HasColumnName("version_number").IsRequired();
        version.Property(row => row.State).HasColumnName("state").HasColumnType("character varying").IsRequired();
        version.Property(row => row.SchemaVersion).HasColumnName("schema_version").HasColumnType("character varying").IsRequired();
        version.Property(row => row.DefinitionJson).HasColumnName("definition_json").HasColumnType("jsonb").IsRequired();
        version.Property(row => row.CreatedBy).HasColumnName("created_by").HasColumnType("character varying").IsRequired();
        version.Property(row => row.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        version.Property(row => row.PublishedBy).HasColumnName("published_by").HasColumnType("character varying");
        version.Property(row => row.PublishedAt).HasColumnName("published_at").HasColumnType("timestamp with time zone");

        version.HasIndex(row => new { row.ScreenId, row.VersionNumber })
            .IsUnique()
            .HasDatabaseName("uq_hmi_screen_versions_screen_id_version_number");

        version.HasIndex(row => row.ScreenId, "ux_one_draft_per_screen")
            .IsUnique()
            .HasFilter("state = 'DRAFT'")
            .HasDatabaseName("ux_one_draft_per_screen");

        // Najviše JEDNA objavljena verzija po ekranu.
        version.HasIndex(row => row.ScreenId, "ux_one_published_per_screen")
            .IsUnique()
            .HasFilter("state = 'PUBLISHED'")
            .HasDatabaseName("ux_one_published_per_screen");
    }
}
