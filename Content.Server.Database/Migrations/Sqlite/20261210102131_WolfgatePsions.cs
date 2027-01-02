using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class WolfgatePsions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "wolfgate_esper_file",
                columns: table => new
                {
                    profile_id = table.Column<int>(type: "INTEGER", nullable: false),
                    number = table.Column<int>(type: "INTEGER", nullable: false),
                    name = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    species = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    seen = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    certificate = table.Column<int>(type: "INTEGER", nullable: false),
                    signer = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    signed_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    withdrawn_at = table.Column<DateTime>(type: "TEXT", nullable: true),
                    withdrawn_by = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    withdrawn_with = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    asked_by_id = table.Column<int>(type: "INTEGER", nullable: true),
                    asked_by = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    asked_why = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    written_up = table.Column<bool>(type: "INTEGER", nullable: false),
                    entry = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    entry_by = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_esper_file", x => x.profile_id);
                    table.ForeignKey(
                        name: "FK_wolfgate_esper_file_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_psion",
                columns: table => new
                {
                    profile_id = table.Column<int>(type: "INTEGER", nullable: false),
                    rank = table.Column<int>(type: "INTEGER", nullable: false),
                    primary_discipline = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    secondary_discipline = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    affinity = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    experience = table.Column<float>(type: "REAL", nullable: false),
                    colour = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    keystones = table.Column<string>(type: "TEXT", nullable: false),
                    undercurrent_barred = table.Column<bool>(type: "INTEGER", nullable: false),
                    practice = table.Column<string>(type: "TEXT", nullable: false),
                    astral = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_psion", x => x.profile_id);
                    table.ForeignKey(
                        name: "FK_wolfgate_psion_profile_profile_id",
                        column: x => x.profile_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "wolfgate_psion_bond",
                columns: table => new
                {
                    first_id = table.Column<int>(type: "INTEGER", nullable: false),
                    second_id = table.Column<int>(type: "INTEGER", nullable: false),
                    strength = table.Column<float>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_wolfgate_psion_bond", x => new { x.first_id, x.second_id });
                    table.ForeignKey(
                        name: "FK_wolfgate_psion_bond_profile_first_id",
                        column: x => x.first_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_wolfgate_psion_bond_profile_second_id",
                        column: x => x.second_id,
                        principalTable: "profile",
                        principalColumn: "profile_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_wolfgate_psion_bond_second_id",
                table: "wolfgate_psion_bond",
                column: "second_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "wolfgate_esper_file");

            migrationBuilder.DropTable(
                name: "wolfgate_psion");

            migrationBuilder.DropTable(
                name: "wolfgate_psion_bond");
        }
    }
}
