using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using ScadaLattice.Infrastructure.AlarmRepository.Postgres;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres.Migrations;

[DbContext(typeof(AlarmDbContext))]
partial class AlarmDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder
            .HasAnnotation("ProductVersion", "8.0.11")
            .HasAnnotation("Relational:MaxIdentifierLength", 63);

        modelBuilder.Entity<AlarmProjectReferenceRecord>(entity =>
        {
            entity.Property(row => row.Id).HasColumnType("uuid").HasColumnName("id");
            entity.HasKey("Id").HasName("pk_projects");
            entity.ToTable("projects", table => table.ExcludeFromMigrations());
        });

        modelBuilder.Entity<AlarmRuleRecord>(entity =>
        {
            entity.Property(row => row.Id).HasColumnType("uuid").HasColumnName("id");
            entity.Property(row => row.ProjectId).HasColumnType("uuid").HasColumnName("project_id");
            entity.Property(row => row.InstanceId).HasColumnType("uuid").HasColumnName("instance_id");
            entity.Property(row => row.Name).IsRequired().HasMaxLength(150).HasColumnType("character varying(150)").HasColumnName("name");
            entity.Property(row => row.Description).HasMaxLength(2000).HasColumnType("character varying(2000)").HasColumnName("description");
            entity.Property(row => row.ConditionJson).IsRequired().HasColumnType("jsonb").HasColumnName("condition");
            entity.Property(row => row.Severity).IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("severity");
            entity.Property(row => row.Priority).HasColumnType("integer").HasColumnName("priority");
            entity.Property(row => row.Enabled).HasColumnType("boolean").HasColumnName("enabled");
            entity.Property(row => row.Version).IsConcurrencyToken().HasColumnType("integer").HasColumnName("version");
            entity.Property(row => row.CreatedAt).HasColumnType("timestamp with time zone").HasColumnName("created_at");
            entity.Property(row => row.UpdatedAt).HasColumnType("timestamp with time zone").HasColumnName("updated_at");
            entity.HasKey("Id").HasName("pk_alarm_rules");
            entity.HasAlternateKey("ProjectId", "Id").HasName("uq_alarm_rules_project_id_id");
            entity.HasIndex("ProjectId", "Enabled").HasDatabaseName("ix_alarm_rules_project_enabled");
            entity.ToTable("alarm_rules", table =>
            {
                table.HasCheckConstraint("ck_alarm_rules_version", "version >= 1");
                table.HasCheckConstraint("ck_alarm_rules_name", "char_length(name) BETWEEN 1 AND 150 AND name = btrim(name)");
                table.HasCheckConstraint("ck_alarm_rules_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.HasCheckConstraint("ck_alarm_rules_updated_at", "updated_at >= created_at");
            });
            entity.HasOne<AlarmProjectReferenceRecord>().WithMany().HasForeignKey("ProjectId")
                .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_alarm_rules_projects_project_id");
        });

        modelBuilder.Entity<AlarmOccurrenceRecord>(entity =>
        {
            entity.Property(row => row.Id).HasColumnType("uuid").HasColumnName("id");
            entity.Property(row => row.AlarmRuleId).HasColumnType("uuid").HasColumnName("alarm_rule_id");
            entity.Property(row => row.ProjectId).HasColumnType("uuid").HasColumnName("project_id");
            entity.Property(row => row.InstanceId).HasColumnType("uuid").HasColumnName("instance_id");
            entity.Property(row => row.RuleVersion).HasColumnType("integer").HasColumnName("rule_version");
            entity.Property(row => row.ConditionSnapshotJson).IsRequired().HasColumnType("jsonb").HasColumnName("condition_snapshot");
            entity.Property(row => row.State).IsRequired().HasMaxLength(24).HasColumnType("character varying(24)").HasColumnName("state");
            entity.Property(row => row.Severity).IsRequired().HasMaxLength(16).HasColumnType("character varying(16)").HasColumnName("severity");
            entity.Property(row => row.Priority).HasColumnType("integer").HasColumnName("priority");
            entity.Property(row => row.ActivatedAt).HasColumnType("timestamp with time zone").HasColumnName("activated_at");
            entity.Property(row => row.ClearedAt).HasColumnType("timestamp with time zone").HasColumnName("cleared_at");
            entity.Property(row => row.AcknowledgedAt).HasColumnType("timestamp with time zone").HasColumnName("acknowledged_at");
            entity.Property(row => row.AcknowledgedByUserId).HasMaxLength(128).HasColumnType("character varying(128)").HasColumnName("acknowledged_by_user_id");
            entity.Property(row => row.TriggerContextJson).IsRequired().HasColumnType("jsonb").HasColumnName("trigger_context");
            entity.HasKey("Id").HasName("pk_alarm_occurrences");
            entity.HasIndex("ProjectId", "State", "ActivatedAt").HasDatabaseName("ix_alarm_occurrences_project_state_activated_at");
            entity.HasIndex("ProjectId", "AlarmRuleId", "ActivatedAt").HasDatabaseName("ix_alarm_occurrences_project_rule_activated_at");
            entity.ToTable("alarm_occurrences", table =>
            {
                table.HasCheckConstraint("ck_alarm_occurrences_state", "state IN ('ACTIVE_UNACK', 'ACTIVE_ACK', 'CLEARED_UNACK', 'CLEARED_ACK')");
                table.HasCheckConstraint("ck_alarm_occurrences_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.HasCheckConstraint("ck_alarm_occurrences_rule_version", "rule_version >= 1");
                table.HasCheckConstraint("ck_alarm_occurrences_cleared_at", "(state IN ('CLEARED_UNACK', 'CLEARED_ACK')) = (cleared_at IS NOT NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_acknowledged", "(state IN ('ACTIVE_ACK', 'CLEARED_ACK')) = (acknowledged_at IS NOT NULL AND acknowledged_by_user_id IS NOT NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_ack_fields", "(acknowledged_at IS NULL) = (acknowledged_by_user_id IS NULL)");
                table.HasCheckConstraint("ck_alarm_occurrences_time_order", "(cleared_at IS NULL OR cleared_at >= activated_at) AND (acknowledged_at IS NULL OR acknowledged_at >= activated_at)");
            });
            entity.HasOne<AlarmRuleRecord>().WithMany()
                .HasForeignKey("ProjectId", "AlarmRuleId")
                .HasPrincipalKey(nameof(AlarmRuleRecord.ProjectId), nameof(AlarmRuleRecord.Id))
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("fk_alarm_occurrences_rules_project_id_alarm_rule_id");
        });
#pragma warning restore 612, 618
    }
}
