using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TicketFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "fields",
                schema: "tickets",
                table: "tickets",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_tickets_fields",
                schema: "tickets",
                table: "tickets",
                column: "fields")
                .Annotation("Npgsql:IndexMethod", "gin");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_tickets_fields",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "fields",
                schema: "tickets",
                table: "tickets");
        }
    }
}
