using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Projects.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week12People : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "focus_factor",
                schema: "projects",
                table: "projects",
                type: "numeric(3,2)",
                precision: 3,
                scale: 2,
                nullable: false,
                defaultValue: 0.8m);

            migrationBuilder.AddColumn<bool>(
                name: "inherit_calendar",
                schema: "projects",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "require_points",
                schema: "projects",
                table: "projects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "deactivated",
                schema: "projects",
                table: "members",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "template_statuses",
                schema: "projects",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    template = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_template_statuses", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_template_statuses_org_id",
                schema: "projects",
                table: "template_statuses",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_template_statuses_org_id_template",
                schema: "projects",
                table: "template_statuses",
                columns: new[] { "org_id", "template" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "template_statuses",
                schema: "projects");

            migrationBuilder.DropColumn(
                name: "focus_factor",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "inherit_calendar",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "require_points",
                schema: "projects",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "deactivated",
                schema: "projects",
                table: "members");
        }
    }
}
