using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectImportIdempotency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_project_idempotency_action",
                table: "project_idempotency");

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_idempotency_action",
                table: "project_idempotency",
                sql: "action IN ('CREATE', 'COPY', 'IMPORT')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_project_idempotency_action",
                table: "project_idempotency");

            migrationBuilder.AddCheckConstraint(
                name: "ck_project_idempotency_action",
                table: "project_idempotency",
                sql: "action IN ('CREATE', 'COPY')");
        }
    }
}
