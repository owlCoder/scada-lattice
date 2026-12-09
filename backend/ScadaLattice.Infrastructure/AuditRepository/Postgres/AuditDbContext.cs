using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository.Postgres;

public sealed class AuditDbContext : DbContext
{
    public const string MigrationsHistoryTable = "__EFMigrationsHistory_Audit";

    public AuditDbContext(DbContextOptions<AuditDbContext> options)
        : base(options)
    {
    }

    public DbSet<AuditRecord> Audit => Set<AuditRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditRecord>(audit =>
        {
            audit.ToTable("audit", table =>
            {
                table.HasCheckConstraint("ck_audit_category", "category IN ('SECURITY', 'CONFIGURATION', 'PROCESS')");
                table.HasCheckConstraint("ck_audit_outcome", "outcome IN ('SUCCEEDED', 'DENIED', 'FAILED')");
                table.HasCheckConstraint(
                    "ck_audit_action",
                    @"action ~ '^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$'");
                table.HasCheckConstraint(
                    "ck_audit_reason",
                    "(outcome = 'SUCCEEDED' AND reason IS NULL) OR (outcome <> 'SUCCEEDED' AND reason IS NOT NULL)");
            });

            audit.HasKey(row => row.Id).HasName("pk_audit");
            audit.Property(row => row.Id).HasColumnName("id");
            audit.Property(row => row.OccurredAt).HasColumnName("occurred_at");
            audit.Property(row => row.Category).HasColumnName("category").HasMaxLength(32).IsRequired();
            audit.Property(row => row.Action).HasColumnName("action").HasMaxLength(AuditEvent.MaxActionLength).IsRequired();
            audit.Property(row => row.Outcome).HasColumnName("outcome").HasMaxLength(32).IsRequired();
            audit.Property(row => row.CorrelationId).HasColumnName("correlation_id").HasMaxLength(AuditEvent.MaxIdentifierLength).IsRequired();
            audit.Property(row => row.ActorId).HasColumnName("actor_id").HasMaxLength(AuditEvent.MaxIdentifierLength);
            audit.Property(row => row.ProjectId).HasColumnName("project_id");
            audit.Property(row => row.InstanceId).HasColumnName("instance_id");
            audit.Property(row => row.ResourceId).HasColumnName("resource_id").HasMaxLength(AuditEvent.MaxIdentifierLength);
            audit.Property(row => row.Reason).HasColumnName("reason").HasMaxLength(AuditEvent.MaxReasonLength);
            audit.Property(row => row.PreviousState).HasColumnName("previous_state").HasColumnType("jsonb");
            audit.Property(row => row.NewState).HasColumnName("new_state").HasColumnType("jsonb");
            audit.Property(row => row.Version).HasColumnName("version").HasMaxLength(AuditEvent.MaxVersionLength);

            audit.HasIndex(row => row.OccurredAt).HasDatabaseName("ix_audit_occurred_at");
            audit.HasIndex(row => row.CorrelationId).HasDatabaseName("ix_audit_correlation_id");
            audit.HasIndex(row => row.ProjectId).HasDatabaseName("ix_audit_project_id");
        });
    }
}
