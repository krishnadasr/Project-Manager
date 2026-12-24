using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orgs.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week13Setup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "setup_closed_at",
                schema: "orgs",
                table: "orgs",
                type: "timestamp with time zone",
                nullable: true);

            // Orgs that already work with the app don't need "Getting started".
            migrationBuilder.Sql("UPDATE orgs.orgs SET setup_closed_at = now()");

            migrationBuilder.CreateTable(
                name: "activation_events",
                schema: "orgs",
                columns: table => new
                {
                    org_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_activation_events", x => new { x.org_key, x.name });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activation_events",
                schema: "orgs");

            migrationBuilder.DropColumn(
                name: "setup_closed_at",
                schema: "orgs",
                table: "orgs");
        }
    }
}
