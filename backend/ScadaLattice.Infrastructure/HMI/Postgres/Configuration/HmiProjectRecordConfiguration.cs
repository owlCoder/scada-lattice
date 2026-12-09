using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

public sealed class HmiProjectRecordConfiguration : IEntityTypeConfiguration<ProjectRecord>
{
    public void Configure(EntityTypeBuilder<ProjectRecord> project)
    {
        project.ToTable("projects", table => table.ExcludeFromMigrations());
        project.HasKey(row => row.Id).HasName("pk_projects");
        project.Property(row => row.Id).HasColumnName("id");
        project.Ignore(row => row.Name);
        project.Ignore(row => row.ConfigVersion);
        project.Ignore(row => row.Status);
        project.Ignore(row => row.OwnerId);
        project.Ignore(row => row.CreatedAt);
        project.Ignore(row => row.UpdatedAt);
        project.Ignore(row => row.Versions);
    }
}
