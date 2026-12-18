using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Projects.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProjectsSetup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "projects",
                table: "projects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "projects",
                table: "projects",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<string>(
                name: "description",
                schema: "projects",
                table: "projects",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "estimates",
                schema: "projects",
                table: "projects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "lead_user_id",
                schema: "projects",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "sprint_length_weeks",
                schema: "projects",
                table: "projects",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateOnly>(
                name: "start_date",
                schema: "projects",
                table: "projects",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "target_end",
                schema: "projects",
                table: "projects",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "template",
                schema: "projects",
                table: "projects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "visibility",
                schema: "projects",
                table: "projects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "keys",
                schema: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    key = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_keys", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "members",
                schema: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_members", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "stars",
                schema: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stars", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "statuses",
                schema: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    wip_limit = table.Column<int>(type: "integer", nullable: true),
                    deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_statuses", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_keys_org_id",
                schema: "projects",
                table: "keys",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_keys_org_id_key",
                schema: "projects",
                table: "keys",
                columns: new[] { "org_id", "key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_members_org_id",
                schema: "projects",
                table: "members",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_members_project_id_email",
                schema: "projects",
                table: "members",
                columns: new[] { "project_id", "email" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_members_user_id",
                schema: "projects",
                table: "members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_stars_org_id",
                schema: "projects",
                table: "stars",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_stars_user_id_project_id",
                schema: "projects",
                table: "stars",
                columns: new[] { "user_id", "project_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_statuses_org_id",
                schema: "projects",
                table: "statuses",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_statuses_project_id_position",
                schema: "projects",
                table: "statuses",
                columns: new[] { "project_id", "position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "keys",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "members",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "stars",
                schema: "projects");

            migrationBuilder.DropTable(
                name: "statuses",
                schema: "projects");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "description",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "estimates",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "lead_user_id",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "sprint_length_weeks",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "start_date",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "target_end",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "template",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "visibility",
                schema: "projects",
                table: "projects");
        }
    }
}
