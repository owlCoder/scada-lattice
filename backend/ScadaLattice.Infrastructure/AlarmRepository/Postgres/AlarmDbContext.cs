using Microsoft.EntityFrameworkCore;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

public sealed class AlarmDbContext(DbContextOptions<AlarmDbContext> options) : DbContext(options)
{
    public const string MigrationsHistoryTable = "__EFMigrationsHistory_Alarms";

    public DbSet<AlarmRuleRecord> AlarmRules => Set<AlarmRuleRecord>();

    public DbSet<AlarmOccurrenceRecord> AlarmOccurrences => Set<AlarmOccurrenceRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AlarmProjectReferenceRecord>(project =>
        {
            // ProjectRepository owns this table and its migrations. AlarmDbContext only models the FK target.
            project.ToTable("projects", table => table.ExcludeFromMigrations());
            project.HasKey(row => row.Id).HasName("pk_projects");
            project.Property(row => row.Id).HasColumnName("id");
        });

        modelBuilder.Entity<AlarmRuleRecord>(rule =>
        {
            rule.ToTable("alarm_rules", table =>
            {
                table.HasCheckConstraint("ck_alarm_rules_version", "version >= 1");
                table.HasCheckConstraint("ck_alarm_rules_name", "char_length(name) BETWEEN 1 AND 150 AND name = btrim(name)");
                table.HasCheckConstraint("ck_alarm_rules_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.HasCheckConstraint("ck_alarm_rules_updated_at", "updated_at >= created_at");
            });

            rule.HasKey(row => row.Id).HasName("pk_alarm_rules");
            rule.HasAlternateKey(row => new { row.ProjectId, row.Id }).HasName("uq_alarm_rules_project_id_id");
            rule.Property(row => row.Id).HasColumnName("id");
            rule.Property(row => row.ProjectId).HasColumnName("project_id");
            rule.Property(row => row.InstanceId).HasColumnName("instance_id");
            rule.Property(row => row.Name).HasColumnName("name").HasMaxLength(AlarmRuleLength.Name).IsRequired();
            rule.Property(row => row.Description).HasColumnName("description").HasMaxLength(AlarmRuleLength.Description);
            rule.Property(row => row.ConditionJson).HasColumnName("condition").HasColumnType("jsonb").IsRequired();
            rule.Property(row => row.Severity).HasColumnName("severity").HasMaxLength(16).IsRequired();
            rule.Property(row => row.Priority).HasColumnName("priority");
            rule.Property(row => row.Enabled).HasColumnName("enabled");
            rule.Property(row => row.Version).HasColumnName("version").IsConcurrencyToken();
            rule.Property(row => row.CreatedAt).HasColumnName("created_at");
            rule.Property(row => row.UpdatedAt).HasColumnName("updated_at");
            rule.HasIndex(row => new { row.ProjectId, row.Enabled }).HasDatabaseName("ix_alarm_rules_project_enabled");
            rule.HasOne<AlarmProjectReferenceRecord>()
                .WithMany()
                .HasForeignKey(row => row.ProjectId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_alarm_rules_projects_project_id");
        });

        modelBuilder.Entity<AlarmOccurrenceRecord>(occurrence =>
        {
            occurrence.ToTable("alarm_occurrences", table =>
            {
                table.HasCheckConstraint("ck_alarm_occurrences_state", "state IN ('ACTIVE_UNACK', 'ACTIVE_ACK', 'CLEARED_UNACK', 'CLEARED_ACK')");
                table.HasCheckConstraint("ck_alarm_occurrences_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.HasCheckConstraint("ck_alarm_occurrences_rule_version", "rule_version >= 1");
                table.HasCheckConstraint("ck_alarm_occurrences_cleared_at", "(state IN ('CLEARED_UNACK', 'CLEARED_ACK')) = (cleared_at IS NOT NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_acknowledged", "(state IN ('ACTIVE_ACK', 'CLEARED_ACK')) = (acknowledged_at IS NOT NULL AND acknowledged_by_user_id IS NOT NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_ack_fields", "(acknowledged_at IS NULL) = (acknowledged_by_user_id IS NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_time_order", "(cleared_at IS NULL OR cleared_at >= activated_at) AND (acknowledged_at IS NULL OR acknowledged_at >= activated_at)");
            });

            occurrence.HasKey(row => row.Id).HasName("pk_alarm_occurrences");
            occurrence.Property(row => row.Id).HasColumnName("id");
            occurrence.Property(row => row.AlarmRuleId).HasColumnName("alarm_rule_id");
            occurrence.Property(row => row.ProjectId).HasColumnName("project_id");
            occurrence.Property(row => row.InstanceId).HasColumnName("instance_id");
            occurrence.Property(row => row.RuleVersion).HasColumnName("rule_version");
            occurrence.Property(row => row.ConditionSnapshotJson).HasColumnName("condition_snapshot").HasColumnType("jsonb").IsRequired();
            occurrence.Property(row => row.State).HasColumnName("state").HasMaxLength(24).IsRequired();
            occurrence.Property(row => row.Severity).HasColumnName("severity").HasMaxLength(16).IsRequired();
            occurrence.Property(row => row.Priority).HasColumnName("priority");
            occurrence.Property(row => row.ActivatedAt).HasColumnName("activated_at");
            occurrence.Property(row => row.ClearedAt).HasColumnName("cleared_at");
            occurrence.Property(row => row.AcknowledgedAt).HasColumnName("acknowledged_at");
            occurrence.Property(row => row.AcknowledgedByUserId).HasColumnName("acknowledged_by_user_id").HasMaxLength(128);
            occurrence.Property(row => row.TriggerContextJson).HasColumnName("trigger_context").HasColumnType("jsonb").IsRequired();
            occurrence.HasIndex(row => new { row.ProjectId, row.State, row.ActivatedAt })
                .HasDatabaseName("ix_alarm_occurrences_project_state_activated_at");
            occurrence.HasIndex(row => new { row.ProjectId, row.AlarmRuleId, row.ActivatedAt })
                .HasDatabaseName("ix_alarm_occurrences_project_rule_activated_at");
            occurrence.HasOne<AlarmRuleRecord>()
                .WithMany()
                .HasForeignKey(row => new { row.ProjectId, row.AlarmRuleId })
                .HasPrincipalKey(rule => new { rule.ProjectId, rule.Id })
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_alarm_occurrences_rules_project_id_alarm_rule_id");
        });
    }

    private static class AlarmRuleLength
    {
        public const int Name = 150;
        public const int Description = 2000;
    }
}

/// <summary>Key-only mapping to the table owned by ProjectDbContext.</summary>
internal sealed class AlarmProjectReferenceRecord
{
    public Guid Id { get; set; }
}
