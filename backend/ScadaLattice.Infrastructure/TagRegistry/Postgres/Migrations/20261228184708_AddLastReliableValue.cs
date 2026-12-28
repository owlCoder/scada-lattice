using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddLastReliableValue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reliable_measured_at",
                table: "tag_current_values",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "reliable_value_boolean",
                table: "tag_current_values",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "reliable_value_float",
                table: "tag_current_values",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reliable_value_integer",
                table: "tag_current_values",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_tag_current_values_reliable_value",
                table: "tag_current_values",
                sql: "num_nonnulls(reliable_value_float, reliable_value_integer, reliable_value_boolean) = num_nonnulls(reliable_measured_at)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_tag_current_values_reliable_value",
                table: "tag_current_values");

            migrationBuilder.DropColumn(
                name: "reliable_measured_at",
                table: "tag_current_values");

            migrationBuilder.DropColumn(
                name: "reliable_value_boolean",
                table: "tag_current_values");

            migrationBuilder.DropColumn(
                name: "reliable_value_float",
                table: "tag_current_values");

            migrationBuilder.DropColumn(
                name: "reliable_value_integer",
                table: "tag_current_values");
        }
    }
}
