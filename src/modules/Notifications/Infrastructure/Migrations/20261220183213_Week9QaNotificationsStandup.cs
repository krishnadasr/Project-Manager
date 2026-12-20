using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Notifications.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week9QaNotificationsStandup : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "count",
                schema: "notifications",
                table: "notifications",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "digest_pending",
                schema: "notifications",
                table: "notifications",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "in_app",
                schema: "notifications",
                table: "notifications",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "path",
                schema: "notifications",
                table: "notifications",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "settings",
                schema: "notifications",
                columns: table => new
                {
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<List<string>>(type: "text[]", nullable: true),
                    time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    working_days = table.Column<List<int>>(type: "integer[]", nullable: false),
                    standup_at = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    last_digest_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_settings", x => new { x.org_id, x.user_id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_notifications_digest_pending",
                schema: "notifications",
                table: "notifications",
                column: "digest_pending",
                filter: "digest_pending");

            migrationBuilder.CreateIndex(
                name: "IX_notifications_user_id_ticket_id_created_at",
                schema: "notifications",
                table: "notifications",
                columns: new[] { "user_id", "ticket_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_settings_org_id",
                schema: "notifications",
                table: "settings",
                column: "org_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "settings",
                schema: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_notifications_digest_pending",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropIndex(
                name: "IX_notifications_user_id_ticket_id_created_at",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "count",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "digest_pending",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "in_app",
                schema: "notifications",
                table: "notifications");

            migrationBuilder.DropColumn(
                name: "path",
                schema: "notifications",
                table: "notifications");
        }
    }
}
