using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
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
                    wolfgate_cathedral_name_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    character_name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    round_id = table.Column<int>(type: "INTEGER", nullable: false),
                    cause = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    deaths = table.Column<int>(type: "INTEGER", nullable: false),
                    died = table.Column<DateTime>(type: "TEXT", nullable: false),
                    fate = table.Column<int>(type: "INTEGER", nullable: false)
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
