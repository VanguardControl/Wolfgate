using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class WolfgateProteanAppearance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "protean_accent",
                table: "profile",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "protean_puddle",
                table: "profile",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "protean_accent",
                table: "profile");

            migrationBuilder.DropColumn(
                name: "protean_puddle",
                table: "profile");
        }
    }
}
