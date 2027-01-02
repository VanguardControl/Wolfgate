using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateCathedralNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_cathedral_name",
                columns: table => new
                {
                    wolfgate_cathedral_name_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    character_name = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    cause = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    deaths = table.Column<int>(type: "integer", nullable: false),
                    died = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    fate = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_cathedral_name", x => x.wolfgate_cathedral_name_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_cathedral_name_round_id_character_name",
                table: "wolfgate_cathedral_name",
                columns: new[] { "round_id", "character_name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_cathedral_name");
        }
    }
}
