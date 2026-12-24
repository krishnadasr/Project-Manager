using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week13Insights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dashboard_layouts",
                schema: "tickets",
                columns: table => new
                {
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    scope = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    widgets = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dashboard_layouts", x => new { x.org_id, x.user_id, x.scope });
                });

            migrationBuilder.CreateTable(
                name: "flow_days",
                schema: "tickets",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_do = table.Column<int>(type: "integer", nullable: false),
                    in_progress = table.Column<int>(type: "integer", nullable: false),
                    done = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_flow_days", x => new { x.project_id, x.day });
                });

            migrationBuilder.CreateTable(
                name: "ticket_flow",
                schema: "tickets",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    done_day = table.Column<DateOnly>(type: "date", nullable: true),
                    status_hours = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_flow", x => x.ticket_id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dashboard_layouts_org_id",
                schema: "tickets",
                table: "dashboard_layouts",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_flow_days_org_id",
                schema: "tickets",
                table: "flow_days",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_flow_org_id",
                schema: "tickets",
                table: "ticket_flow",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_flow_org_id_done_day",
                schema: "tickets",
                table: "ticket_flow",
                columns: new[] { "org_id", "done_day" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dashboard_layouts",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "flow_days",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "ticket_flow",
                schema: "tickets");
        }
    }
}
