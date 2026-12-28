using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class InitialTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false, collation: "C"),
                    data_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    access = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    unit = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    min_float = table.Column<double>(type: "double precision", nullable: true),
                    max_float = table.Column<double>(type: "double precision", nullable: true),
                    min_integer = table.Column<long>(type: "bigint", nullable: true),
                    max_integer = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tags", x => x.id);
                    table.CheckConstraint("ck_tags_access", "access IN ('read', 'readwrite')");
                    table.CheckConstraint("ck_tags_data_type", "data_type IN ('float', 'integer', 'boolean')");
                    table.CheckConstraint("ck_tags_key", "key ~ '^[A-Za-z][A-Za-z0-9._-]*$'");
                    table.CheckConstraint("ck_tags_range_order", "min_float < max_float AND min_integer < max_integer");
                    table.CheckConstraint("ck_tags_range_type", "(data_type = 'float' OR (min_float IS NULL AND max_float IS NULL)) AND (data_type = 'integer' OR (min_integer IS NULL AND max_integer IS NULL))");
                    table.CheckConstraint("ck_tags_source_kind", "source_kind IN ('simulator', 'csv')");
                    table.CheckConstraint("ck_tags_unit", "unit IS NULL OR data_type <> 'boolean'");
                });

            migrationBuilder.CreateIndex(
                name: "uq_tags_project_id_source_id_key",
                table: "tags",
                columns: new[] { "project_id", "source_id", "key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tags");
        }
    }
}
