using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.AuditRepository.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class InitialAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "audit",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    actor_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    instance_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resource_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    reason = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    previous_state = table.Column<string>(type: "jsonb", nullable: true),
                    new_state = table.Column<string>(type: "jsonb", nullable: true),
                    version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit", x => x.id);
                    table.CheckConstraint("ck_audit_action", "action ~ '^[a-z][a-z0-9_]*(\\.[a-z][a-z0-9_]*)+$'");
                    table.CheckConstraint("ck_audit_category", "category IN ('SECURITY', 'CONFIGURATION', 'PROCESS')");
                    table.CheckConstraint("ck_audit_outcome", "outcome IN ('SUCCEEDED', 'DENIED', 'FAILED')");
                    table.CheckConstraint("ck_audit_reason", "(outcome = 'SUCCEEDED' AND reason IS NULL) OR (outcome <> 'SUCCEEDED' AND reason IS NOT NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "ix_audit_correlation_id",
                table: "audit",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_occurred_at",
                table: "audit",
                column: "occurred_at");

            migrationBuilder.CreateIndex(
                name: "ix_audit_project_id",
                table: "audit",
                column: "project_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit");
        }
    }
}
