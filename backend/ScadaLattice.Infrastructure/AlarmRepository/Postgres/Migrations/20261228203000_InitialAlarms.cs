using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres.Migrations;

[DbContext(typeof(AlarmDbContext))]
[Migration("20261228203000_InitialAlarms")]
public partial class InitialAlarms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "alarm_rules",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                condition = table.Column<string>(type: "jsonb", nullable: false),
                severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false),
                enabled = table.Column<bool>(type: "boolean", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_alarm_rules", row => row.id);
                table.UniqueConstraint("uq_alarm_rules_project_id_id", row => new { row.project_id, row.id });
                table.CheckConstraint("ck_alarm_rules_version", "version >= 1");
                table.CheckConstraint("ck_alarm_rules_name", "char_length(name) BETWEEN 1 AND 150 AND name = btrim(name)");
                table.CheckConstraint("ck_alarm_rules_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.CheckConstraint("ck_alarm_rules_updated_at", "updated_at >= created_at");
                table.ForeignKey(
                    name: "fk_alarm_rules_projects_project_id",
                    column: row => row.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "alarm_occurrences",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                alarm_rule_id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                rule_version = table.Column<int>(type: "integer", nullable: false),
                condition_snapshot = table.Column<string>(type: "jsonb", nullable: false),
                state = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                severity = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                priority = table.Column<int>(type: "integer", nullable: false),
                activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                cleared_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                acknowledged_by_user_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                trigger_context = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_alarm_occurrences", row => row.id);
                table.CheckConstraint("ck_alarm_occurrences_state", "state IN ('ACTIVE_UNACK', 'ACTIVE_ACK', 'CLEARED_UNACK', 'CLEARED_ACK')");
                table.CheckConstraint("ck_alarm_occurrences_severity", "severity IN ('INFO', 'WARNING', 'MAJOR', 'CRITICAL')");
                table.CheckConstraint("ck_alarm_occurrences_rule_version", "rule_version >= 1");
                table.CheckConstraint("ck_alarm_occurrences_cleared_at", "(state IN ('CLEARED_UNACK', 'CLEARED_ACK')) = (cleared_at IS NOT NULL)");
                table.CheckConstraint("ck_alarm_occurrences_acknowledged", "(state IN ('ACTIVE_ACK', 'CLEARED_ACK')) = (acknowledged_at IS NOT NULL AND acknowledged_by_user_id IS NOT NULL)");
                table.CheckConstraint("ck_alarm_occurrences_ack_fields", "(acknowledged_at IS NULL) = (acknowledged_by_user_id IS NULL)");
                table.CheckConstraint("ck_alarm_occurrences_time_order", "(cleared_at IS NULL OR cleared_at >= activated_at) AND (acknowledged_at IS NULL OR acknowledged_at >= activated_at)");
                table.ForeignKey(
                    name: "fk_alarm_occurrences_rules_project_id_alarm_rule_id",
                    columns: row => new { row.project_id, row.alarm_rule_id },
                    principalTable: "alarm_rules",
                    principalColumns: new[] { "project_id", "id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_alarm_rules_project_enabled",
            table: "alarm_rules",
            columns: new[] { "project_id", "enabled" });

        migrationBuilder.CreateIndex(
            name: "ix_alarm_occurrences_project_state_activated_at",
            table: "alarm_occurrences",
            columns: new[] { "project_id", "state", "activated_at" });

        migrationBuilder.CreateIndex(
            name: "ix_alarm_occurrences_project_rule_activated_at",
            table: "alarm_occurrences",
            columns: new[] { "project_id", "alarm_rule_id", "activated_at" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "alarm_occurrences");
        migrationBuilder.DropTable(name: "alarm_rules");
    }
}
