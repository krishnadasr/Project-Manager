using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week8TicketsMilestonesMyDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "milestone_id",
                schema: "tickets",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "checklist_items",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    done = table.Column<bool>(type: "boolean", nullable: false),
                    rank = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_checklist_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "key_aliases",
                schema: "tickets",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_key_aliases", x => new { x.project_id, x.number });
                });

            migrationBuilder.CreateTable(
                name: "links",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    other_ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_links", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "milestones",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    target_date = table.Column<DateOnly>(type: "date", nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    version_tag = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_milestones", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "my_day_plans",
                schema: "tickets",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pinned = table.Column<bool>(type: "boolean", nullable: false),
                    order = table.Column<double>(type: "double precision", nullable: true),
                    bucket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    week = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_my_day_plans", x => new { x.user_id, x.item_id });
                });

            migrationBuilder.CreateTable(
                name: "todos",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_todos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "watchers",
                schema: "tickets",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reviewer = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watchers", x => new { x.ticket_id, x.user_id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_milestone_id",
                schema: "tickets",
                table: "tickets",
                column: "milestone_id");

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_org_id",
                schema: "tickets",
                table: "checklist_items",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_checklist_items_ticket_id",
                schema: "tickets",
                table: "checklist_items",
                column: "ticket_id");

            migrationBuilder.CreateIndex(
                name: "IX_key_aliases_org_id",
                schema: "tickets",
                table: "key_aliases",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_links_org_id",
                schema: "tickets",
                table: "links",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_links_ticket_id_other_ticket_id_type",
                schema: "tickets",
                table: "links",
                columns: new[] { "ticket_id", "other_ticket_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_milestones_org_id",
                schema: "tickets",
                table: "milestones",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_milestones_project_id",
                schema: "tickets",
                table: "milestones",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_my_day_plans_org_id",
                schema: "tickets",
                table: "my_day_plans",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_todos_org_id",
                schema: "tickets",
                table: "todos",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_todos_user_id",
                schema: "tickets",
                table: "todos",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_watchers_org_id",
                schema: "tickets",
                table: "watchers",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_watchers_user_id",
                schema: "tickets",
                table: "watchers",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "checklist_items",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "key_aliases",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "links",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "milestones",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "my_day_plans",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "todos",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "watchers",
                schema: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_milestone_id",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "milestone_id",
                schema: "tickets",
                table: "tickets");
        }
    }
}
