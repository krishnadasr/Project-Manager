using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week11SearchViews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "start_date",
                schema: "tickets",
                table: "tickets",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "branch_status_id",
                schema: "tickets",
                table: "git_automation",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pr_merged_status_id",
                schema: "tickets",
                table: "git_automation",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "pr_opened_status_id",
                schema: "tickets",
                table: "git_automation",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<NpgsqlTsVector>(
                name: "search",
                schema: "tickets",
                table: "tickets",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "setweight(to_tsvector('english', coalesce(title, '')), 'A') || setweight(to_tsvector('english', coalesce(description, '')), 'B')",
                stored: true);

            migrationBuilder.CreateTable(
                name: "saved_views",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    query = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    shared = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_saved_views", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_search",
                schema: "tickets",
                table: "tickets",
                column: "search")
                .Annotation("Npgsql:IndexMethod", "GIN");

            migrationBuilder.CreateIndex(
                name: "IX_saved_views_org_id",
                schema: "tickets",
                table: "saved_views",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_saved_views_project_id",
                schema: "tickets",
                table: "saved_views",
                column: "project_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "saved_views",
                schema: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_search",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "search",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "start_date",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "branch_status_id",
                schema: "tickets",
                table: "git_automation");

            migrationBuilder.DropColumn(
                name: "pr_merged_status_id",
                schema: "tickets",
                table: "git_automation");

            migrationBuilder.DropColumn(
                name: "pr_opened_status_id",
                schema: "tickets",
                table: "git_automation");
        }
    }
}
