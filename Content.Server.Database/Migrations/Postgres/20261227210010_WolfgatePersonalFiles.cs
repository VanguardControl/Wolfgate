using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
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
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    personnel = table.Column<string>(type: "text", nullable: false),
                    medical = table.Column<string>(type: "text", nullable: false),
                    security = table.Column<string>(type: "text", nullable: false),
                    private_notes = table.Column<string>(type: "text", nullable: false),
                    answers = table.Column<string>(type: "text", nullable: false),
                    facts = table.Column<string>(type: "text", nullable: false),
                    sides = table.Column<string>(type: "text", nullable: false),
                    card = table.Column<string>(type: "text", nullable: false),
                    filed_with = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
                    wolfgate_personal_file_entry_id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    profile_id = table.Column<int>(type: "integer", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    kind = table.Column<int>(type: "integer", nullable: false),
                    side = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    author_name = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    author_title = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    author_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<int>(type: "integer", nullable: false),
                    state_time = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    forged = table.Column<bool>(type: "boolean", nullable: false)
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
                    player_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    locked_by = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    locked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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
