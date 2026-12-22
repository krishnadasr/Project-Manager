using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orgs.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Week12People : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<DateOnly>>(
                name: "holidays",
                schema: "orgs",
                table: "orgs",
                type: "date[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "time_zone",
                schema: "orgs",
                table: "orgs",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Asia/Kolkata");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "two_factor_required_at",
                schema: "orgs",
                table: "orgs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<List<int>>(
                name: "working_days",
                schema: "orgs",
                table: "orgs",
                type: "integer[]",
                nullable: false,
                defaultValueSql: "'{1,2,3,4,5}'");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deactivated_at",
                schema: "orgs",
                table: "members",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "skills",
                schema: "orgs",
                table: "members",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "title",
                schema: "orgs",
                table: "members",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "weekly_hours",
                schema: "orgs",
                table: "members",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 40m);

            migrationBuilder.CreateTable(
                name: "audit_entries",
                schema: "orgs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    action = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    target = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    target_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_audit_entries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "logos",
                schema: "orgs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    content_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_logos", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "team_members",
                schema: "orgs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    team_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_team_members", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teams",
                schema: "orgs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    lead_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_teams", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "time_off",
                schema: "orgs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    org_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    half_day = table.Column<bool>(type: "boolean", nullable: false),
                    reason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_time_off", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_org_id",
                schema: "orgs",
                table: "audit_entries",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_audit_entries_org_id_at",
                schema: "orgs",
                table: "audit_entries",
                columns: new[] { "org_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_logos_org_id",
                schema: "orgs",
                table: "logos",
                column: "org_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_team_members_org_id",
                schema: "orgs",
                table: "team_members",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_team_members_team_id_user_id",
                schema: "orgs",
                table: "team_members",
                columns: new[] { "team_id", "user_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_team_members_user_id",
                schema: "orgs",
                table: "team_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_teams_org_id",
                schema: "orgs",
                table: "teams",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_time_off_org_id",
                schema: "orgs",
                table: "time_off",
                column: "org_id");

            migrationBuilder.CreateIndex(
                name: "IX_time_off_org_id_end_date",
                schema: "orgs",
                table: "time_off",
                columns: new[] { "org_id", "end_date" });

            // Append-only, enforced by the database: rows can't change, and only the retention job (it sets pm.audit_purge) can delete old ones.
            migrationBuilder.Sql("""
                CREATE FUNCTION orgs.audit_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF TG_OP = 'DELETE' AND current_setting('pm.audit_purge', true) = 'on' AND OLD.at < now() - interval '30 days' THEN
                        RETURN OLD;
                    END IF;
                    RAISE EXCEPTION 'The audit log is append-only.';
                END $$;
                CREATE TRIGGER audit_append_only BEFORE UPDATE OR DELETE ON orgs.audit_entries FOR EACH ROW EXECUTE FUNCTION orgs.audit_append_only();
                CREATE TRIGGER audit_no_truncate BEFORE TRUNCATE ON orgs.audit_entries FOR EACH STATEMENT EXECUTE FUNCTION orgs.audit_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "audit_entries",
                schema: "orgs");

            migrationBuilder.DropTable(
                name: "logos",
                schema: "orgs");

            migrationBuilder.DropTable(
                name: "team_members",
                schema: "orgs");

            migrationBuilder.DropTable(
                name: "teams",
                schema: "orgs");

            migrationBuilder.DropTable(
                name: "time_off",
                schema: "orgs");

            migrationBuilder.DropColumn(
                name: "holidays",
                schema: "orgs",
                table: "orgs");

            migrationBuilder.DropColumn(
                name: "time_zone",
                schema: "orgs",
                table: "orgs");

            migrationBuilder.DropColumn(
                name: "two_factor_required_at",
                schema: "orgs",
                table: "orgs");

            migrationBuilder.DropColumn(
                name: "working_days",
                schema: "orgs",
                table: "orgs");

            migrationBuilder.DropColumn(
                name: "deactivated_at",
                schema: "orgs",
                table: "members");

            migrationBuilder.DropColumn(
                name: "skills",
                schema: "orgs",
                table: "members");

            migrationBuilder.DropColumn(
                name: "title",
                schema: "orgs",
                table: "members");

            migrationBuilder.DropColumn(
                name: "weekly_hours",
                schema: "orgs",
                table: "members");
        }
    }
}
