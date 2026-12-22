using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week12EmailOrg : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "org_id",
                schema: "notifications",
                table: "email_queue",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_email_queue_org_id_status",
                schema: "notifications",
                table: "email_queue",
                columns: new[] { "org_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_email_queue_org_id_status",
                schema: "notifications",
                table: "email_queue");

            migrationBuilder.DropColumn(
                name: "org_id",
                schema: "notifications",
                table: "email_queue");
        }
    }
}
