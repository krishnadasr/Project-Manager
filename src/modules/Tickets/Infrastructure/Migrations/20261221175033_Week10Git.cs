using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week10Git : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "first_commit_at",
                schema: "tickets",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pr_merged_at",
                schema: "tickets",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pr_opened_at",
                schema: "tickets",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "verified_at",
                schema: "tickets",
                table: "tickets",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "git_automation",
                schema: "tickets",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pr_opened = table.Column<bool>(type: "boolean", nullable: false),
                    pr_merged = table.Column<bool>(type: "boolean", nullable: false),
                    branch_created = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_automation", x => x.project_id);
                });

            migrationBuilder.CreateTable(
                name: "git_branches",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_branches", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_checks",
                schema: "tickets",
                columns: table => new
                {
                    repo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_checks", x => new { x.repo_id, x.sha, x.name });
                });

            migrationBuilder.CreateTable(
                name: "git_commits",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    message = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    author = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_commits", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_deliveries",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    @event = table.Column<string>(name: "event", type: "character varying(50)", maxLength: 50, nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payload = table.Column<string>(type: "text", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_deliveries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_installations",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    provider = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    installation_id = table.Column<long>(type: "bigint", nullable: false),
                    account = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    connected_by = table.Column<Guid>(type: "uuid", nullable: false),
                    connected_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_installations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_links",
                schema: "tickets",
                columns: table => new
                {
                    ticket_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_links", x => new { x.ticket_id, x.kind, x.item_id });
                });

            migrationBuilder.CreateTable(
                name: "git_pull_requests",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<int>(type: "integer", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    state = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    draft = table.Column<bool>(type: "boolean", nullable: false),
                    merged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    author = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    head_ref = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    head_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    review = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_pull_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "git_repo_links",
                schema: "tickets",
                columns: table => new
                {
                    repo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_repo_links", x => new { x.repo_id, x.project_id });
                });

            migrationBuilder.CreateTable(
                name: "git_repos",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    installation_id = table.Column<long>(type: "bigint", nullable: false),
                    external_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    full_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_git_repos", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_git_automation_org_id",
                schema: "tickets",
                table: "git_automation",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_branches_org_id",
                schema: "tickets",
                table: "git_branches",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_branches_repo_id_name",
                schema: "tickets",
                table: "git_branches",
                columns: new[] { "repo_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_git_checks_org_id",
                schema: "tickets",
                table: "git_checks",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_commits_org_id",
                schema: "tickets",
                table: "git_commits",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_commits_repo_id_sha",
                schema: "tickets",
                table: "git_commits",
                columns: new[] { "repo_id", "sha" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_git_deliveries_received_at",
                schema: "tickets",
                table: "git_deliveries",
                column: "received_at");

            migrationBuilder.CreateIndex(
                name: "IX_git_installations_installation_id",
                schema: "tickets",
                table: "git_installations",
                column: "installation_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_git_installations_org_id",
                schema: "tickets",
                table: "git_installations",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_links_item_id",
                schema: "tickets",
                table: "git_links",
                column: "item_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_links_org_id",
                schema: "tickets",
                table: "git_links",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_pull_requests_org_id",
                schema: "tickets",
                table: "git_pull_requests",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_pull_requests_repo_id_head_sha",
                schema: "tickets",
                table: "git_pull_requests",
                columns: new[] { "repo_id", "head_sha" });

            migrationBuilder.CreateIndex(
                name: "IX_git_pull_requests_repo_id_number",
                schema: "tickets",
                table: "git_pull_requests",
                columns: new[] { "repo_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_git_repo_links_org_id",
                schema: "tickets",
                table: "git_repo_links",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_repo_links_project_id",
                schema: "tickets",
                table: "git_repo_links",
                column: "project_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_repos_external_id",
                schema: "tickets",
                table: "git_repos",
                column: "external_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_git_repos_installation_id",
                schema: "tickets",
                table: "git_repos",
                column: "installation_id");

            migrationBuilder.CreateIndex(
                name: "IX_git_repos_org_id",
                schema: "tickets",
                table: "git_repos",
                column: "org_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "git_automation",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_branches",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_checks",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_commits",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_deliveries",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_installations",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_links",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_pull_requests",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_repo_links",
                schema: "tickets");

            migrationBuilder.DropTable(
                name: "git_repos",
                schema: "tickets");

            migrationBuilder.DropColumn(
                name: "first_commit_at",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "pr_merged_at",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "pr_opened_at",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "verified_at",
                schema: "tickets",
                table: "tickets");
        }
    }
}
