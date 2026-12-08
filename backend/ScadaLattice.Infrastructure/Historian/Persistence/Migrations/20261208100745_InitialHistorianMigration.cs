using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ScadaLattice.Infrastructure.Historian.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialHistorianMigration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tag_readings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    TagId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ValueType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    FloatValue = table.Column<double>(type: "double precision", nullable: true),
                    IntegerValue = table.Column<long>(type: "bigint", nullable: true),
                    BooleanValue = table.Column<bool>(type: "boolean", nullable: true),
                    Quality = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false),
                    SimulatedAtSeconds = table.Column<double>(type: "double precision", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tag_readings", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tag_readings_ProjectId_TagId_ReceivedAt",
                table: "tag_readings",
                columns: new[] { "ProjectId", "TagId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_tag_readings_ProjectId_TagId_SimulatedAtSeconds",
                table: "tag_readings",
                columns: new[] { "ProjectId", "TagId", "SimulatedAtSeconds" });

            migrationBuilder.CreateIndex(
                name: "IX_tag_readings_TagId_Sequence",
                table: "tag_readings",
                columns: new[] { "TagId", "Sequence" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tag_readings");
        }
    }
}
