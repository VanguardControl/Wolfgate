using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgatePersonalFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_personal_file",
                columns: table => new
                {
                    profile_id = table.Column<int>(type: "INTEGER", nullable: false),
                    personnel = table.Column<string>(type: "TEXT", nullable: false),
                    medical = table.Column<string>(type: "TEXT", nullable: false),
                    security = table.Column<string>(type: "TEXT", nullable: false),
                    private_notes = table.Column<string>(type: "TEXT", nullable: false),
                    answers = table.Column<string>(type: "TEXT", nullable: false),
                    facts = table.Column<string>(type: "TEXT", nullable: false),
                    sides = table.Column<string>(type: "TEXT", nullable: false),
                    card = table.Column<string>(type: "TEXT", nullable: false),
                    filed_with = table.Column<string>(type: "TEXT", nullable: false),
                    updated_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_personal_file", x => x.profile_id);
                    table.ForeignKey(
                        name: "FK_wolfgate_personal_file_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_personal_file_entry",
                columns: table => new
                {
                    wolfgate_personal_file_entry_id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    profile_id = table.Column<int>(type: "INTEGER", nullable: false),
                    round_id = table.Column<int>(type: "INTEGER", nullable: false),
                    kind = table.Column<int>(type: "INTEGER", nullable: false),
                    side = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    author_name = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    author_title = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                    author_user_id = table.Column<Guid>(type: "TEXT", nullable: true),
                    time = table.Column<DateTime>(type: "TEXT", nullable: false),
                    state = table.Column<int>(type: "INTEGER", nullable: false),
                    state_time = table.Column<DateTime>(type: "TEXT", nullable: false),
                    forged = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_personal_file_entry", x => x.wolfgate_personal_file_entry_id);
                    table.ForeignKey(
                        name: "FK_wolfgate_personal_file_entry_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_personal_file_lock",
                columns: table => new
                {
                    player_user_id = table.Column<Guid>(type: "TEXT", nullable: false),
                    locked_by = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    locked_at = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_personal_file_lock", x => x.player_user_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_personal_file_entry_profile_id",
                table: "wolfgate_personal_file_entry",
                column: "profile_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_personal_file");

            migrationBuilder.DropTable(
                name: "wolfgate_personal_file_entry");

            migrationBuilder.DropTable(
                name: "wolfgate_personal_file_lock");
        }
    }
}
