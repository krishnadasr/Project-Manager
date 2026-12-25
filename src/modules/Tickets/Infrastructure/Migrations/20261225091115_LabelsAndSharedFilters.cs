using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LabelsAndSharedFilters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<Guid>>(
                name: "also_project_ids",
                schema: "tickets",
                table: "saved_views",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.AddColumn<List<Guid>>(
                name: "shared_with",
                schema: "tickets",
                table: "saved_views",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "'{}'::uuid[]");

            migrationBuilder.CreateTable(
                name: "labels",
                schema: "tickets",
                columns: table => new
                {
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_labels", x => new { x.project_id, x.name });
                });

            migrationBuilder.CreateIndex(
                name: "IX_labels_org_id",
                schema: "tickets",
                table: "labels",
                column: "org_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "labels",
                schema: "tickets");

            migrationBuilder.DropColumn(
                name: "also_project_ids",
                schema: "tickets",
                table: "saved_views");

            migrationBuilder.DropColumn(
                name: "shared_with",
                schema: "tickets",
                table: "saved_views");
        }
    }
}
