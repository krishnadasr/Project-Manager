using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week9QaNotificationsStandup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "escalation_level",
                schema: "tickets",
                table: "tickets",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "reminders",
                schema: "tickets",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reminders", x => new { x.ticket_id, x.kind, x.due_date });
                });

            migrationBuilder.CreateTable(
                name: "standups",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    day = table.Column<DateOnly>(type: "date", nullable: false),
                    done = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    next = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    blockers = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_standups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_cases",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    suite_id = table.Column<Guid>(type: "uuid", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    preconditions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    steps = table.Column<List<string>>(type: "text[]", nullable: false),
                    expected = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    tags = table.Column<List<string>>(type: "text[]", nullable: false),
                    story_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_cases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_results",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_id = table.Column<Guid>(type: "uuid", nullable: false),
                    case_version = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    preconditions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    steps = table.Column<List<string>>(type: "text[]", nullable: false),
                    expected = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    priority = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    story_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    by_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    file_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    bug_ticket_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_results", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_runs",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sprint_id = table.Column<Guid>(type: "uuid", nullable: true),
                    milestone_id = table.Column<Guid>(type: "uuid", nullable: true),
                    environment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    assignee_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "test_suites",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_test_suites", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reminders_org_id",
                schema: "tickets",
                table: "reminders",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_standups_day",
                schema: "tickets",
                table: "standups",
                column: "day");

            migrationBuilder.CreateIndex(
                name: "IX_standups_org_id",
                schema: "tickets",
                table: "standups",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_standups_user_id_day",
                schema: "tickets",
                table: "standups",
                columns: new[] { "user_id", "day" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_test_cases_org_id",
                schema: "tickets",
                table: "test_cases",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_cases_project_id",
                schema: "tickets",
                table: "test_cases",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_results_org_id",
                schema: "tickets",
                table: "test_results",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_results_run_id",
                schema: "tickets",
                table: "test_results",
                column: "run_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_runs_milestone_id",
                schema: "tickets",
                table: "test_runs",
                column: "milestone_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_runs_org_id",
                schema: "tickets",
                table: "test_runs",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_runs_project_id",
                schema: "tickets",
                table: "test_runs",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_suites_org_id",
                schema: "tickets",
                table: "test_suites",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_test_suites_project_id",
                schema: "tickets",
                table: "test_suites",
                column: "project_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reminders",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "standups",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "test_cases",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "test_results",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "test_runs",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "test_suites",
                schema: "tickets");

            migrationBuilder.DropColumn(
                name: "escalation_level",
                schema: "tickets",
                table: "tickets");
        }
    }
}
