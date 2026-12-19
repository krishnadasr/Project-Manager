using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Sprints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "sprint_id",
                schema: "tickets",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "sprint_days",
                schema: "tickets",
                columns: table => new
                {
                    sprint_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    remaining_points = table.Column<decimal>(type: "numeric(9,1)", precision: 9, scale: 1, nullable: false),
                    remaining_hours = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sprint_days", x => new { x.sprint_id, x.day });
                });

            migrationBuilder.CreateTable(
                name: "sprints",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    goal = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    committed_points = table.Column<decimal>(type: "numeric(9,1)", precision: 9, scale: 1, nullable: true),
                    committed_hours = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: true),
                    done_points = table.Column<decimal>(type: "numeric(9,1)", precision: 9, scale: 1, nullable: true),
                    carried_over = table.Column<int>(type: "integer", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sprints", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_project_id_sprint_id",
                schema: "tickets",
                table: "tickets",
                columns: new[] { "project_id", "sprint_id" });

            migrationBuilder.CreateIndex(
                name: "IX_sprint_days_org_id",
                schema: "tickets",
                table: "sprint_days",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "ix_sprints_one_active",
                schema: "tickets",
                table: "sprints",
                column: "project_id",
                unique: true,
                filter: "status = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_sprints_org_id",
                schema: "tickets",
                table: "sprints",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_sprints_project_id_number",
                schema: "tickets",
                table: "sprints",
                columns: new[] { "project_id", "number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sprint_days",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "sprints",
                schema: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_project_id_sprint_id",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "sprint_id",
                schema: "tickets",
                table: "tickets");
        }
    }
}
