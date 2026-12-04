using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "project_idempotency",
                columns: table => new
                {
                    user_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    action = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false, collation: "C"),
                    idempotency_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false, collation: "C"),
                    request_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    result_contract = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    result_json = table.Column<string>(type: "jsonb", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_idempotency", x => new { x.user_id, x.action, x.idempotency_key });
                    table.CheckConstraint("ck_project_idempotency_action", "action IN ('CREATE', 'COPY')");
                    table.CheckConstraint("ck_project_idempotency_fingerprint", "request_fingerprint ~ '^[0-9A-F]{64}$'");
                    table.CheckConstraint("ck_project_idempotency_key", "idempotency_key ~ '^[A-Za-z0-9._:-]{1,128}$'");
                    table.CheckConstraint("ck_project_idempotency_result_contract", "char_length(result_contract) BETWEEN 1 AND 128 AND result_contract = btrim(result_contract)");
                    table.CheckConstraint("ck_project_idempotency_result_object", "jsonb_typeof(result_json) = 'object'");
                    table.CheckConstraint("ck_project_idempotency_user_id", "char_length(user_id) BETWEEN 1 AND 128 AND user_id = btrim(user_id)");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_idempotency");
        }
    }
}
