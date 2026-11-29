using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class InitialProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    config_version = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    owner_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_projects", x => x.id);
                    table.CheckConstraint("ck_projects_config_version", "config_version >= 1");
                    table.CheckConstraint("ck_projects_name_length", "char_length(name) >= 3 AND char_length(name) <= 100 AND name = btrim(name)");
                    table.CheckConstraint("ck_projects_owner_id", "char_length(owner_id) >= 1 AND char_length(owner_id) <= 128 AND owner_id = btrim(owner_id)");
                    table.CheckConstraint("ck_projects_updated_at", "updated_at >= created_at");
                });

            migrationBuilder.CreateTable(
                name: "project_config_versions",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_project_config_versions", x => new { x.project_id, x.version });
                    table.CheckConstraint("ck_project_config_versions_changed_by", "char_length(changed_by) >= 1 AND char_length(changed_by) <= 128 AND changed_by = btrim(changed_by)");
                    table.CheckConstraint("ck_project_config_versions_number", "version >= 1");
                    table.CheckConstraint("ck_project_config_versions_reason", "(version = 1 AND reason IN ('CREATED', 'IMPORTED', 'COPIED')) OR (version > 1 AND reason = 'CONFIG_CHANGED')");
                    table.ForeignKey(
                        name: "FK_project_config_versions_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "uq_projects_owner_id_name",
                table: "projects",
                columns: new[] { "owner_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "project_config_versions");

            migrationBuilder.DropTable(
                name: "projects");
        }
    }
}
