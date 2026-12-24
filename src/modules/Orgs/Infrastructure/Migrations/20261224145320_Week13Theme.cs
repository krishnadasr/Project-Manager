using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orgs.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week13Theme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "theme",
                schema: "orgs",
                table: "orgs",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "theme",
                schema: "orgs",
                table: "orgs");
        }
    }
}
