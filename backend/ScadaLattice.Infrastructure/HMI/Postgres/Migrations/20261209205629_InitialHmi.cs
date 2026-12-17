using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.HMI.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class InitialHmi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hmi_screens",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    width = table.Column<int>(type: "integer", nullable: false),
                    height = table.Column<int>(type: "integer", nullable: false),
                    edit_version = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<string>(type: "character varying", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hmi_screens", x => x.id);
                    table.CheckConstraint("ck_hmi_screens_edit_version", "edit_version >= 1");
                    table.CheckConstraint("ck_hmi_screens_height", "height > 0");
                    table.CheckConstraint("ck_hmi_screens_width", "width > 0");
                    table.ForeignKey(
                        name: "fk_hmi_screens_projects_project_id",
                        column: x => x.project_id,
                        principalTable: "projects",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "hmi_screen_versions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    screen_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    state = table.Column<string>(type: "character varying", nullable: false),
                    schema_version = table.Column<string>(type: "character varying", nullable: false),
                    definition_json = table.Column<string>(type: "jsonb", nullable: false),
                    created_by = table.Column<string>(type: "character varying", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_by = table.Column<string>(type: "character varying", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_hmi_screen_versions", x => x.id);
                    table.CheckConstraint("ck_hmi_screen_versions_published_pair", "((state IN ('PUBLISHED','ARCHIVED') AND published_by IS NOT NULL AND published_at IS NOT NULL) OR (state = 'DRAFT' AND published_by IS NULL AND published_at IS NULL))");
                    table.CheckConstraint("ck_hmi_screen_versions_state", "state IN ('DRAFT','PUBLISHED','ARCHIVED')");
                    table.ForeignKey(
                        name: "fk_hmi_screen_versions_screen_id",
                        column: x => x.screen_id,
                        principalTable: "hmi_screens",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "uq_hmi_screen_versions_screen_id_version_number",
                table: "hmi_screen_versions",
                columns: new[] { "screen_id", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_one_draft_per_screen",
                table: "hmi_screen_versions",
                column: "screen_id",
                unique: true,
                filter: "state = 'DRAFT'");

            migrationBuilder.CreateIndex(
                name: "ux_one_published_per_screen",
                table: "hmi_screen_versions",
                column: "screen_id",
                unique: true,
                filter: "state = 'PUBLISHED'");

            migrationBuilder.CreateIndex(
                name: "uq_hmi_screens_project_id_name",
                table: "hmi_screens",
                columns: new[] { "project_id", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hmi_screen_versions");

            migrationBuilder.DropTable(
                name: "hmi_screens");
        }
    }
}
