using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tickets.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week12Workload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "import_id",
                schema: "tickets",
                table: "tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "actor_user_id",
                schema: "tickets",
                table: "activity",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "imports",
                schema: "tickets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    project_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    file_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    count = table.Column<int>(type: "integer", nullable: false),
                    mapping = table.Column<string>(type: "jsonb", nullable: false),
                    undone_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_imports", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tickets_import_id",
                schema: "tickets",
                table: "tickets",
                column: "import_id");

            migrationBuilder.CreateIndex(
                name: "IX_activity_actor_user_id_at",
                schema: "tickets",
                table: "activity",
                columns: new[] { "actor_user_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_imports_org_id",
                schema: "tickets",
                table: "imports",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_imports_project_id",
                schema: "tickets",
                table: "imports",
                column: "project_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "imports",
                schema: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_tickets_import_id",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropIndex(
                name: "IX_activity_actor_user_id_at",
                schema: "tickets",
                table: "activity");

            migrationBuilder.DropColumn(
                name: "import_id",
                schema: "tickets",
                table: "tickets");

            migrationBuilder.DropColumn(
                name: "actor_user_id",
                schema: "tickets",
                table: "activity");
        }
    }
}
