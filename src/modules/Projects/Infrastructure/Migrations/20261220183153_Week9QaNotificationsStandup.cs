using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Projects.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week9QaNotificationsStandup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "escalate_after_days",
                schema: "projects",
                table: "projects",
                type: "integer",
                nullable: false,
                defaultValue: 2); // existing projects escalate after 2 working days
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "escalate_after_days",
                schema: "projects",
                table: "projects");
        }
    }
}
