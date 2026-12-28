using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddTagCurrentValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tag_current_values",
                columns: table => new
                {
                    tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    value_float = table.Column<double>(type: "double precision", nullable: true),
                    value_integer = table.Column<long>(type: "bigint", nullable: true),
                    value_boolean = table.Column<bool>(type: "boolean", nullable: true),
                    reading_quality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    quality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    sequence = table.Column<long>(type: "bigint", nullable: false),
                    simulated_at_ticks = table.Column<long>(type: "bigint", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    measured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tag_current_values", x => x.tag_id);
                    table.CheckConstraint("ck_tag_current_values_quality", "quality = reading_quality OR quality = 'STALE'");
                    table.CheckConstraint("ck_tag_current_values_reading_quality", "reading_quality IN ('GOOD', 'UNCERTAIN', 'BAD', 'STALE')");
                    table.CheckConstraint("ck_tag_current_values_sequence", "sequence >= 0");
                    table.CheckConstraint("ck_tag_current_values_simulated_at", "simulated_at_ticks >= 0");
                    table.CheckConstraint("ck_tag_current_values_value", "num_nonnulls(value_float, value_integer, value_boolean) = 1 OR (num_nonnulls(value_float, value_integer, value_boolean) = 0 AND reading_quality = 'BAD')");
                    table.ForeignKey(
                        name: "fk_tag_current_values_tags",
                        column: x => x.tag_id,
                        principalTable: "tags",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tag_current_values");
        }
    }
}
