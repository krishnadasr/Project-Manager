using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BoardRank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "rank",
                schema: "tickets",
                table: "tickets",
                type: "double precision",
                nullable: false,
                defaultValue: 0.0);

            // Existing tickets keep their creation order on the board.
            migrationBuilder.Sql("UPDATE tickets.tickets SET rank = number;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rank",
                schema: "tickets",
                table: "tickets");
        }
    }
}
