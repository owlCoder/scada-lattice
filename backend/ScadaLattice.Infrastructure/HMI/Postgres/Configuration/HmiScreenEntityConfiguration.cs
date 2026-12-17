using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Entities;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

public sealed class HmiScreenEntityConfiguration : IEntityTypeConfiguration<HmiScreenEntity>
{
    public void Configure(EntityTypeBuilder<HmiScreenEntity> screen)
    {
        screen.ToTable("hmi_screens", table =>
        {
            table.HasCheckConstraint("ck_hmi_screens_width", "width > 0");
            table.HasCheckConstraint("ck_hmi_screens_height", "height > 0");
            table.HasCheckConstraint("ck_hmi_screens_edit_version", "edit_version >= 1");
        });

        screen.HasKey(row => row.Id).HasName("pk_hmi_screens");
        screen.Property(row => row.Id).HasColumnName("id").ValueGeneratedNever();
        screen.Property(row => row.ProjectId).HasColumnName("project_id").IsRequired();
        screen.Property(row => row.Name).HasColumnName("name").HasColumnType("character varying(200)").HasMaxLength(200).IsRequired();
        screen.Property(row => row.Description).HasColumnName("description").HasColumnType("text");
        screen.Property(row => row.Width).HasColumnName("width").IsRequired();
        screen.Property(row => row.Height).HasColumnName("height").IsRequired();
        screen.Property(row => row.EditVersion)
            .HasColumnName("edit_version")
            .IsConcurrencyToken()
            .IsRequired();
        screen.Property(row => row.CreatedBy).HasColumnName("created_by").HasColumnType("character varying").IsRequired();
        screen.Property(row => row.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").IsRequired();
        screen.Property(row => row.UpdatedAt).HasColumnName("updated_at").HasColumnType("timestamp with time zone").IsRequired();

        screen.HasIndex(row => new { row.ProjectId, row.Name })
            .IsUnique()
            .HasDatabaseName("uq_hmi_screens_project_id_name");

        screen.HasOne<ProjectRecord>()
            .WithMany()
            .HasForeignKey(row => row.ProjectId)
            .HasConstraintName("fk_hmi_screens_projects_project_id")
            .OnDelete(DeleteBehavior.Restrict);

        screen.HasMany(row => row.Versions)
            .WithOne(version => version.Screen)
            .HasForeignKey(version => version.ScreenId)
            .HasConstraintName("fk_hmi_screen_versions_screen_id")
            .OnDelete(DeleteBehavior.Restrict);
    }
}
