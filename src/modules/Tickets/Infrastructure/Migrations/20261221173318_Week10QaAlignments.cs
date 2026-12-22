using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week10QaAlignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_test_cases_project_id",
                schema: "tickets",
                table: "test_cases");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "finished_at",
                schema: "tickets",
                table: "test_runs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "number",
                schema: "tickets",
                table: "test_cases",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Existing cases get TC-1, TC-2 … per project in creation order (ids are UUID v7, time-ordered).
            migrationBuilder.Sql("UPDATE tickets.test_cases c SET number = n.rn FROM (SELECT id, row_number() OVER (PARTITION BY project_id ORDER BY id) AS rn FROM tickets.test_cases) n WHERE c.id = n.id;");

            migrationBuilder.CreateIndex(
                name: "IX_test_cases_project_id_number",
                schema: "tickets",
                table: "test_cases",
                columns: new[] { "project_id", "number" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_test_cases_project_id_number",
                schema: "tickets",
                table: "test_cases");

            migrationBuilder.DropColumn(
                name: "finished_at",
                schema: "tickets",
                table: "test_runs");

            migrationBuilder.DropColumn(
                name: "number",
                schema: "tickets",
                table: "test_cases");

            migrationBuilder.CreateIndex(
                name: "IX_test_cases_project_id",
                schema: "tickets",
                table: "test_cases",
                column: "project_id");
        }
    }
}
