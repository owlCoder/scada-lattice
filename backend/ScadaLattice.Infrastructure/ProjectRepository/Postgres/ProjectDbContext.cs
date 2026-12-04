using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.AccessControl;
using ScadaLattice.Infrastructure.Authentication;
using ScadaLattice.Infrastructure.ProjectIdempotency.Postgres;

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

public sealed class ProjectDbContext : DbContext
{
    public ProjectDbContext(DbContextOptions<ProjectDbContext> options)
        : base(options)
    {
    }

    public DbSet<ProjectRecord> Projects => Set<ProjectRecord>();

    public DbSet<ProjectConfigVersionRecord> ProjectConfigVersions => Set<ProjectConfigVersionRecord>();

    public DbSet<ProjectIdempotencyRecord> ProjectIdempotencyRecords => Set<ProjectIdempotencyRecord>();

    public DbSet<User> Users => Set<User>();

    public DbSet<ProjectMembership> ProjectMemberships => Set<ProjectMembership>();

    public DbSet<UserCredentialRecord> UserCredentials => Set<UserCredentialRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new ProjectIdempotencyRecordConfiguration());
        ProjectAccessModel.Configure(modelBuilder);
        CredentialsModel.Configure(modelBuilder);

        modelBuilder.Entity<ProjectRecord>(project =>
        {
            project.ToTable("projects", table =>
            {
                table.HasCheckConstraint(
                    "ck_projects_name_length",
                    $"char_length(name) >= {ProjectNameRules.MinLength} AND char_length(name) <= {ProjectNameRules.MaxLength} AND name = btrim(name)");
                table.HasCheckConstraint("ck_projects_config_version", "config_version >= 1");
                table.HasCheckConstraint(
                    "ck_projects_owner_id",
                    $"char_length(owner_id) >= 1 AND char_length(owner_id) <= {ExternalUserIdRules.MaxLength} AND owner_id = btrim(owner_id)");
                table.HasCheckConstraint("ck_projects_updated_at", "updated_at >= created_at");
            });

            project.HasKey(row => row.Id).HasName("pk_projects");
            project.Property(row => row.Id).HasColumnName("id");
            project.Property(row => row.Name).HasColumnName("name").HasMaxLength(ProjectNameRules.MaxLength).IsRequired();
            project.Property(row => row.ConfigVersion).HasColumnName("config_version");
            project.Property(row => row.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            project.Property(row => row.OwnerId).HasColumnName("owner_id").HasMaxLength(ExternalUserIdRules.MaxLength).IsRequired();
            project.Property(row => row.CreatedAt).HasColumnName("created_at");
            project.Property(row => row.UpdatedAt).HasColumnName("updated_at");
            project.HasIndex(row => new { row.OwnerId, row.Name })
                .IsUnique()
                .HasDatabaseName("uq_projects_owner_id_name");

            project.HasMany(row => row.Versions)
                .WithOne(version => version.Project)
                .HasForeignKey(version => version.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProjectConfigVersionRecord>(version =>
        {
            version.ToTable("project_config_versions", table =>
            {
                table.HasCheckConstraint("ck_project_config_versions_number", "version >= 1");
                table.HasCheckConstraint(
                    "ck_project_config_versions_reason",
                    "(version = 1 AND reason IN ('CREATED', 'IMPORTED', 'COPIED')) OR (version > 1 AND reason = 'CONFIG_CHANGED')");
                table.HasCheckConstraint(
                    "ck_project_config_versions_changed_by",
                    $"char_length(changed_by) >= 1 AND char_length(changed_by) <= {ExternalUserIdRules.MaxLength} AND changed_by = btrim(changed_by)");
            });

            version.HasKey(row => new { row.ProjectId, row.Version }).HasName("pk_project_config_versions");
            version.Property(row => row.ProjectId).HasColumnName("project_id");
            version.Property(row => row.Version).HasColumnName("version");
            version.Property(row => row.ChangedBy).HasColumnName("changed_by").HasMaxLength(ExternalUserIdRules.MaxLength).IsRequired();
            version.Property(row => row.OccurredAt).HasColumnName("occurred_at");
            version.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(32).IsRequired();
        });
    }
}
